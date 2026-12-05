using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Skills.Domain;

internal sealed partial class Skills(Database database, ITeamDirectory runtime, EngineOptions options, TimeProvider clock) : ISkills, IEventListener<RunStarted>
{
    public const string SaveCommand = "save-skill";
    public const string RollbackCommand = "rollback-skill";
    public const int MaxLength = 100_000;

    private const string Columns = "skill_id, version, created_at, actor, notes, instructions, rolled_back_from";

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex Id();

    public Task<IReadOnlyList<SkillVersion>> CurrentAsync(DbSession session) =>
        session.QueryAsync(
            $"SELECT {Columns} FROM skill_versions s WHERE version = (SELECT MAX(version) FROM skill_versions WHERE skill_id = s.skill_id) ORDER BY skill_id",
            Map);

    public Task<IReadOnlyList<SkillVersion>> HistoryAsync(DbSession session, string skillId) =>
        session.QueryAsync($"SELECT {Columns} FROM skill_versions WHERE skill_id = @SkillId ORDER BY version DESC", Map, new { SkillId = skillId });

    public Task<VersionResult<SkillVersion>> SaveAsync(SaveSkillCommand command, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, SaveCommand, command with { RequestId = string.Empty }, async session =>
        {
            var id = (command.SkillId ?? string.Empty).Trim();
            var instructions = (command.Instructions ?? string.Empty).Trim();
            var problems = new List<string>();
            if (!Id().IsMatch(id))
            {
                problems.Add("The skill ID must be lowercase letters, digits, and dashes.");
            }

            if (instructions.Length == 0)
            {
                problems.Add("The instructions are empty.");
            }

            if (instructions.Length > MaxLength)
            {
                problems.Add($"The instructions are longer than {MaxLength.ToString("N0", CultureInfo.InvariantCulture)} characters.");
            }

            if (problems.Count > 0)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.Invalid, "The skill has problems.", problems);
            }

            var current = await LatestAsync(session, id);
            if ((current?.Version ?? 0) != command.ExpectedVersion)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.Conflict, current is null
                    ? $"Skill '{id}' does not exist yet. Create it with expected version 0."
                    : $"Skill '{id}' changed since you loaded it (now version {current.Version}). Refresh and try again.");
            }

            if (current is not null && current.Instructions == instructions)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.Invalid, "Nothing changed.");
            }

            var saved = await InsertAsync(session, id, (current?.Version ?? 0) + 1, options.OperatorLabel, command.Notes, instructions, null);
            return VersionResult.Ok<SkillVersion>(saved, $"Skill '{id}' version {saved.Version} saved. New runs use it; active runs keep theirs.");
        }, cancellationToken);

    public Task<VersionResult<SkillVersion>> RollbackAsync(RollbackSkillCommand command, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, RollbackCommand, command with { RequestId = string.Empty }, async session =>
        {
            var current = await LatestAsync(session, command.SkillId);
            if (current is null)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.NotFound, $"Skill '{command.SkillId}' was not found.");
            }

            if (current.Version != command.ExpectedVersion)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.Conflict, $"Skill '{command.SkillId}' changed since you loaded it (now version {current.Version}).");
            }

            var target = await session.SingleAsync($"SELECT {Columns} FROM skill_versions WHERE skill_id = @SkillId AND version = @Version", Map, new { command.SkillId, Version = command.ToVersion });
            if (target is null || target.Version == current.Version)
            {
                return VersionResult.Fail<SkillVersion>(ControlErrorKind.Invalid, $"Version {command.ToVersion} is not an earlier version of '{command.SkillId}'.");
            }

            var saved = await InsertAsync(session, current.SkillId, current.Version + 1, options.OperatorLabel, command.Notes ?? $"Rolled back to version {target.Version}.", target.Instructions, target.Version);
            return VersionResult.Ok<SkillVersion>(saved, $"Skill '{current.SkillId}' rolled back to version {target.Version} as version {saved.Version}.");
        }, cancellationToken);

    public async Task<IReadOnlyList<SkillSnapshot>> ForRunAsync(DbSession session, string runId, IReadOnlyList<string> skillIds)
    {
        var pinned = await session.QueryAsync(
            $"SELECT {Columns.Replace("skill_id", "s.skill_id", StringComparison.Ordinal).Replace(", version", ", s.version", StringComparison.Ordinal)} FROM run_skill_pins p JOIN skill_versions s ON s.skill_id = p.skill_id AND s.version = p.version WHERE p.run_id = @RunId",
            Map,
            new { RunId = runId });
        var source = pinned.Count > 0 ? pinned : await CurrentAsync(session);
        var wanted = skillIds.ToHashSet(StringComparer.Ordinal);
        return source.Where(skill => wanted.Contains(skill.SkillId))
            .Select(skill => new SkillSnapshot(skill.SkillId, skill.Version.ToString(CultureInfo.InvariantCulture), skill.Instructions))
            .ToList();
    }

    public Task HandleAsync(DbSession session, RunStarted engineEvent) =>
    session.ExecuteAsync(
        """
            INSERT OR IGNORE INTO run_skill_pins (run_id, skill_id, version)
            SELECT @RunId, skill_id, MAX(version) FROM skill_versions GROUP BY skill_id
            """,
        new { engineEvent.RunId });

    internal async Task SeedAsync(DbSession session)
    {
        if (await session.ScalarAsync<long?>("SELECT COUNT(*) FROM skill_versions") is > 0)
        {
            return;
        }

        foreach (var skill in runtime.SeedSkills())
        {
            await InsertAsync(session, skill.Id, 1, Labels.WorkflowEngine, "Seeded from the skills directory.", skill.Instructions, null);
        }
    }

    private static Task<SkillVersion?> LatestAsync(DbSession session, string skillId) =>
        session.SingleAsync($"SELECT {Columns} FROM skill_versions WHERE skill_id = @SkillId ORDER BY version DESC LIMIT 1", Map, new { SkillId = skillId });

    private async Task<SkillVersion> InsertAsync(DbSession session, string id, long version, string actor, string? notes, string instructions, long? rolledBackFrom)
    {
        var created = new SkillVersion(id, version, clock.GetUtcNow(), actor, string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), instructions, rolledBackFrom);
        await session.ExecuteAsync(
            $"INSERT INTO skill_versions ({Columns}) VALUES (@SkillId, @Version, @CreatedAt, @Actor, @Notes, @Instructions, @RolledBackFrom)",
            new { created.SkillId, created.Version, created.CreatedAt, created.Actor, created.Notes, created.Instructions, created.RolledBackFrom });
        return created;
    }

    private static SkillVersion Map(SqliteDataReader reader) => new(
        reader.Required("skill_id"),
        reader.Number("version"),
        reader.Time("created_at"),
        reader.Required("actor"),
        reader.Text("notes"),
        reader.Required("instructions"),
        reader.NullableLong("rolled_back_from"));
}

internal sealed class SkillsSeed(Skills skills) : ISeed
{
    public int Order => 15;

    public Task SeedAsync(DbSession session, CancellationToken cancellationToken) => skills.SeedAsync(session);
}
