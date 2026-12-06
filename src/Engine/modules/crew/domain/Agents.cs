using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Permissions.Contract;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Crew.Domain;

internal sealed partial class Agents(Database database, IPool pool, IFlows flows, ISkills skills, ITeamDirectory runtime, IPermissions permissions, EngineOptions options, TimeProvider clock) : IAgents
{
    public const string SaveCommand = "save-team";

    private const string Columns = "version, created_at, actor, notes, agents_json";

    private readonly ConcurrentDictionary<long, TeamVersion> versions = new();
    private TeamVersion? latest;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex Key();

    public TeamVersion Latest => latest ?? throw new InvalidOperationException("The team is not loaded yet. The engine seeds and loads it at startup.");

    public async Task<TeamVersion> CurrentAsync(DbSession session)
    {
        var current = await session.SingleAsync($"SELECT {Columns} FROM team_versions ORDER BY version DESC LIMIT 1", Map)
            ?? throw new InvalidOperationException("The team has no version. The engine seeds version 1 at startup.");
        Remember(current);
        return current;
    }

    public async Task<TeamVersion> PinnedAsync(DbSession session, string teamVersion)
    {
        if (!long.TryParse(teamVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return await CurrentAsync(session);
        }

        if (versions.TryGetValue(number, out var cached))
        {
            return cached;
        }

        var stored = await session.SingleAsync($"SELECT {Columns} FROM team_versions WHERE version = @Version", Map, new { Version = number });
        if (stored is null)
        {
            return await CurrentAsync(session);
        }

        Remember(stored);
        return stored;
    }

    public async Task<TeamView> ViewAsync(DbSession session)
    {
        var current = await CurrentAsync(session);
        var history = await session.QueryAsync(
            $"SELECT {Columns} FROM team_versions ORDER BY version DESC LIMIT 20",
            reader =>
            {
                var version = Map(reader);
                return new TeamVersionSummary(version.Version, version.CreatedAt, version.Actor, version.Notes, version.Agents.Count);
            });

        return new TeamView(current, await ProblemsAsync(session, current.Agents), history);
    }

    public async Task<IReadOnlyList<string>> ProblemsAsync(DbSession session, IReadOnlyList<AgentProfileSnapshot> agents)
    {
        var problems = new List<string>();
        if (agents.Count == 0)
        {
            problems.Add("The team needs at least one Agent.");
            return problems;
        }

        foreach (var duplicate in agents.GroupBy(agent => agent.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"Agent ID '{duplicate.Key}' is used more than once.");
        }

        foreach (var duplicate in agents.GroupBy(agent => agent.RoleKey, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"Role '{duplicate.Key}' has more than one Agent. Each role needs exactly one Agent.");
        }

        var catalog = (await pool.CurrentAsync(session)).Catalog;
        foreach (var agent in agents)
        {
            var subject = string.IsNullOrWhiteSpace(agent.Name) ? agent.Id : agent.Label;
            if (!Key().IsMatch(agent.Id ?? string.Empty))
            {
                problems.Add($"{subject}: the ID must be lowercase letters, digits, and dashes.");
            }

            if (!Key().IsMatch(agent.RoleKey ?? string.Empty))
            {
                problems.Add($"{subject}: the role key must be lowercase letters, digits, and dashes.");
            }

            if (agent.RoleKey != RoleKeys.TeamLead && string.IsNullOrWhiteSpace(agent.Name))
            {
                problems.Add($"{subject}: a name is required.");
            }

            if (string.IsNullOrWhiteSpace(agent.RoleTitle))
            {
                problems.Add($"{subject}: a role title is required.");
            }

            if (catalog.Check(agent.Provider ?? string.Empty, agent.Model ?? string.Empty, agent.Effort ?? string.Empty) is { } reason)
            {
                problems.Add($"{subject}: {reason}");
            }

            if (agent.Tier is not null || agent.MinTier is not null || agent.MaxTier is not null)
            {
                int tier = Tiers.Rank(agent.Tier), min = Tiers.Rank(agent.MinTier), max = Tiers.Rank(agent.MaxTier);
                if (tier < 0 || min < 0 || max < 0)
                {
                    problems.Add($"{subject}: tier, minimum tier, and maximum tier must each be one of {string.Join(", ", Tiers.All)}.");
                }
                else if (min > tier || tier > max)
                {
                    problems.Add($"{subject}: the tier {agent.Tier} must lie within {agent.MinTier}–{agent.MaxTier}.");
                }
            }
        }

        var known = (await skills.CurrentAsync(session)).Select(skill => skill.SkillId).ToHashSet(StringComparer.Ordinal);
        foreach (var agent in agents)
        {
            foreach (var missing in agent.Skills.Where(skill => !known.Contains(skill)))
            {
                problems.Add($"{agent.Label}: skill '{missing}' does not exist. Create it on the Skills screen first.");
            }
        }

        var staffed = agents.Select(agent => agent.RoleKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var stage in flows.Active.Stages)
        {
            foreach (var role in new[] { stage.OwnerRole }.Concat(stage.Assignments.Values).OfType<string>().Distinct().Where(role => !staffed.Contains(role)))
            {
                problems.Add($"Stage {stage.Label} needs an Agent with the role '{role}'.");
            }
        }

        problems.AddRange(runtime.CheckProfiles(agents).Select(problem => $"{problem.Subject}: {problem.Message}"));
        return problems;
    }

    public Task<VersionResult<TeamVersion>> SaveAsync(SaveTeamCommand command, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, SaveCommand, command with { RequestId = string.Empty }, async session =>
        {
            var current = await CurrentAsync(session);
            if (current.Version != command.ExpectedVersion)
            {
                return VersionResult.Fail<TeamVersion>(ControlErrorKind.Conflict, $"The team changed since you loaded it (now version {current.Version}). Refresh and try again.");
            }

            var agents = (command.Agents ?? []).Select(Normalize).ToList();
            var problems = await ProblemsAsync(session, agents);
            if (problems.Count > 0)
            {
                return VersionResult.Fail<TeamVersion>(ControlErrorKind.Invalid, "The team has problems.", problems);
            }

            var notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim();
            foreach (var (roleKey, detail) in PermissionChanges(current.Agents, agents))
            {
                await permissions.RecordBaselineChangeAsync(session, roleKey, $"Team version {current.Version + 1}: {detail}", options.OperatorLabel);
            }

            var saved = await InsertAsync(session, current.Version + 1, options.OperatorLabel, notes, agents);
            session.AfterCommit.Add(() => Remember(saved));
            return VersionResult.Ok<TeamVersion>(saved, $"Team version {saved.Version} saved. New runs use it; active runs keep version {current.Version} or earlier.");
        }, cancellationToken);

    internal static IEnumerable<(string RoleKey, string Detail)> PermissionChanges(IReadOnlyList<AgentProfileSnapshot> before, IReadOnlyList<AgentProfileSnapshot> after)
    {
        foreach (var agent in after)
        {
            var old = before.FirstOrDefault(candidate => candidate.RoleKey == agent.RoleKey);
            var added = agent.AllowedCommands.Except(old?.AllowedCommands ?? []).ToList();
            var removed = (old?.AllowedCommands ?? []).Except(agent.AllowedCommands).ToList();
            if (old is not null && old.PermissionMode == agent.PermissionMode && added.Count == 0 && removed.Count == 0)
            {
                continue;
            }

            var parts = new List<string> { $"mode {old?.PermissionMode ?? "none"} -> {agent.PermissionMode}" };
            if (added.Count > 0)
            {
                parts.Add($"added commands: {string.Join(", ", added)}");
            }

            if (removed.Count > 0)
            {
                parts.Add($"removed commands: {string.Join(", ", removed)}");
            }

            yield return (agent.RoleKey, string.Join("; ", parts));
        }

        foreach (var gone in before.Where(agent => after.All(candidate => candidate.RoleKey != agent.RoleKey)))
        {
            yield return (gone.RoleKey, "role removed from the team");
        }
    }

    internal async Task SeedAsync(DbSession session)
    {
        if (await session.ScalarAsync<long?>("SELECT MAX(version) FROM team_versions") is null)
        {
            var seed = runtime.SeedProfiles().Select(Normalize).Select(WithDefaultTiers).ToList();
            await InsertAsync(session, 1, Labels.WorkflowEngine, "Seeded from config/team.json.", seed);
        }

        await CurrentAsync(session);
    }

    private async Task<TeamVersion> InsertAsync(DbSession session, long version, string actor, string? notes, IReadOnlyList<AgentProfileSnapshot> agents)
    {
        var versioned = agents.Select(agent => agent with { ProfileVersion = ProfileVersion(version, agent) }).ToList();
        var created = new TeamVersion(version, clock.GetUtcNow(), actor, notes, versioned);
        await session.ExecuteAsync(
            "INSERT INTO team_versions (version, created_at, actor, notes, agents_json) VALUES (@Version, @CreatedAt, @Actor, @Notes, @Agents)",
            new { created.Version, created.CreatedAt, created.Actor, created.Notes, Agents = EngineJson.Serialize(created.Agents) });
        return created;
    }

    internal static string ProfileVersion(long teamVersion, AgentProfileSnapshot agent)
    {
        var settings = EngineJson.Serialize(agent with { ProfileVersion = string.Empty });
        return $"t{teamVersion}+{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(settings)))[..8]}";
    }

    private static AgentProfileSnapshot Normalize(AgentProfileSnapshot agent) => new(
        (agent.Id ?? string.Empty).Trim(),
        (agent.Name ?? string.Empty).Trim(),
        (agent.RoleKey ?? string.Empty).Trim(),
        (agent.RoleTitle ?? string.Empty).Trim(),
        (agent.Provider ?? string.Empty).Trim(),
        (agent.Model ?? string.Empty).Trim(),
        (agent.Effort ?? string.Empty).Trim(),
        (agent.Traits ?? string.Empty).Trim(),
        (agent.Style ?? string.Empty).Trim(),
        Clean(agent.Skills),
        string.IsNullOrWhiteSpace(agent.PermissionMode) ? PermissionModes.ReadOnly : agent.PermissionMode.Trim(),
        Clean(agent.AllowedCommands),
        Clean(agent.Tools),
        Clean(agent.Memory),
        string.Empty,
        Tier(agent.Tier),
        Tier(agent.MinTier),
        Tier(agent.MaxTier));

    private static string? Tier(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static AgentProfileSnapshot WithDefaultTiers(AgentProfileSnapshot agent)
    {
        var (tier, min, max) = Tiers.DefaultFor(agent.RoleKey);
        return agent with { Tier = agent.Tier ?? tier, MinTier = agent.MinTier ?? min, MaxTier = agent.MaxTier ?? max };
    }

    private static List<string> Clean(IReadOnlyList<string>? values) =>
        (values ?? []).Select(value => (value ?? string.Empty).Trim()).Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    private void Remember(TeamVersion version)
    {
        versions.TryAdd(version.Version, version);
        if (latest is null || version.Version > latest.Version)
        {
            latest = version;
        }
    }

    private static TeamVersion Map(SqliteDataReader reader) => new(
        reader.Number("version"),
        reader.Time("created_at"),
        reader.Required("actor"),
        reader.Text("notes"),
        EngineJson.Deserialize<List<AgentProfileSnapshot>>(reader.Required("agents_json"))!);
}

internal sealed class AgentsSeed(Agents agents) : ISeed
{
    public int Order => 20;

    public Task SeedAsync(DbSession session, CancellationToken cancellationToken) => agents.SeedAsync(session);
}
