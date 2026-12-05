using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Pool.Domain;

internal sealed partial class Pool(Database database, IProviderPool providers, EngineOptions options, TimeProvider clock) : IPool
{
    public const string SaveCommand = "save-pool";

    public static readonly IReadOnlyList<string> DefaultEfforts = ["low", "medium", "high", "xhigh", "max"];

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]*$")]
    private static partial Regex Token();

    public async Task<PoolVersion> CurrentAsync(DbSession session) =>
        await session.SingleAsync("SELECT version, created_at, actor, catalog_json FROM pool_versions ORDER BY version DESC LIMIT 1", Map)
        ?? throw new InvalidOperationException("The pool has no version. The engine seeds version 1 at startup.");

    public async Task<PoolView> ViewAsync(DbSession session, CancellationToken cancellationToken)
    {
        var current = await CurrentAsync(session);
        var status = new List<ProviderStatus>();
        foreach (var provider in current.Catalog.Providers)
        {
            status.Add(await providers.CheckAsync(provider.Name, cancellationToken));
        }

        var quotas = await session.QueryAsync(
            """
            SELECT q.provider, q.captured_at, q.five_hour_json, q.weekly_json, q.provenance, q.detail FROM quota_snapshots q
            WHERE q.captured_at = (SELECT MAX(captured_at) FROM quota_snapshots WHERE provider = q.provider)
            ORDER BY q.provider
            """,
            MapQuota);

        return new PoolView(current, status, quotas);
    }

    public Task<VersionResult<PoolVersion>> SaveAsync(SavePoolCommand command, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, SaveCommand, command with { RequestId = string.Empty }, async session =>
        {
            var current = await CurrentAsync(session);
            if (current.Version != command.ExpectedVersion)
            {
                return VersionResult.Fail<PoolVersion>(ControlErrorKind.Conflict, $"The pool changed since you loaded it (now version {current.Version}). Refresh and try again.");
            }

            var catalog = Normalize(command.Catalog);
            var problems = Validate(catalog, providers.Providers);
            if (problems.Count > 0)
            {
                return VersionResult.Fail<PoolVersion>(ControlErrorKind.Invalid, "The pool has problems.", problems);
            }

            var saved = await InsertAsync(session, current.Version + 1, options.OperatorLabel, catalog);
            return VersionResult.Ok<PoolVersion>(saved, $"Pool version {saved.Version} saved.");
        }, cancellationToken);

    public async Task<IReadOnlyList<QuotaSnapshot>> ProbeQuotaAsync(ProbeQuotaCommand command, CancellationToken cancellationToken)
    {
        PoolVersion current;
        await using (var read = await database.ReadAsync(cancellationToken))
        {
            current = await CurrentAsync(read);
        }

        var targets = command.Provider is { Length: > 0 } one
            ? current.Catalog.Providers.Where(provider => string.Equals(provider.Name, one, StringComparison.OrdinalIgnoreCase))
            : current.Catalog.Providers.Where(provider => provider.Enabled);

        var readings = new List<QuotaReading>();
        foreach (var provider in targets)
        {
            readings.Add(await providers.ReadQuotaAsync(provider.Name, refresh: true, cancellationToken));
        }

        await using var session = await database.BeginAsync(cancellationToken);
        var snapshots = new List<QuotaSnapshot>();
        foreach (var reading in readings)
        {
            var snapshot = new QuotaSnapshot(reading.Provider, reading.CapturedAt, reading.FiveHour, reading.Weekly, reading.Provenance, reading.Detail);
            await session.ExecuteAsync(
                """
                INSERT OR REPLACE INTO quota_snapshots (provider, captured_at, five_hour_json, weekly_json, provenance, detail)
                VALUES (@Provider, @CapturedAt, @FiveHour, @Weekly, @Provenance, @Detail)
                """,
                new
                {
                    snapshot.Provider,
                    snapshot.CapturedAt,
                    FiveHour = snapshot.FiveHour is null ? null : EngineJson.Serialize(snapshot.FiveHour),
                    Weekly = snapshot.Weekly is null ? null : EngineJson.Serialize(snapshot.Weekly),
                    snapshot.Provenance,
                    snapshot.Detail,
                });
            snapshots.Add(snapshot);
        }

        await session.CommitAsync();
        return snapshots;
    }

    internal static PoolCatalog Normalize(PoolCatalog catalog) => new(
        (catalog.Providers ?? [])
            .Select(provider => new PoolProvider(
                (provider.Name ?? string.Empty).Trim(),
                provider.Enabled,
                Distinct(provider.Models),
                Distinct(provider.Efforts)))
            .ToList(),
        Contract.Tiers.All
            .Select(key => new PoolTier(
                key,
                (catalog.Tier(key)?.Candidates ?? [])
                    .Select(candidate => new TierCandidate(
                        (candidate.Provider ?? string.Empty).Trim(),
                        (candidate.Model ?? string.Empty).Trim(),
                        (candidate.Effort ?? string.Empty).Trim(),
                        string.IsNullOrWhiteSpace(candidate.QuotaScope) ? null : candidate.QuotaScope.Trim()))
                    .DistinctBy(candidate => (candidate.Provider.ToLowerInvariant(), candidate.Model.ToLowerInvariant(), candidate.Effort.ToLowerInvariant()))
                    .ToList()))
            .ToList());

    internal static IReadOnlyList<string> Validate(PoolCatalog catalog, IReadOnlyList<string> knownProviders)
    {
        var problems = new List<string>();
        if (catalog.Providers.Count == 0)
        {
            problems.Add("The pool needs at least one provider.");
        }

        foreach (var duplicate in catalog.Providers.GroupBy(provider => provider.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"Provider '{duplicate.Key}' is listed more than once.");
        }

        foreach (var provider in catalog.Providers)
        {
            if (!knownProviders.Contains(provider.Name, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"Provider '{provider.Name}' is not supported by the runtime. Supported: {string.Join(", ", knownProviders)}.");
            }

            if (provider.Enabled && provider.Models.Count == 0)
            {
                problems.Add($"Provider '{provider.Name}' is enabled but lists no model.");
            }

            if (provider.Enabled && provider.Efforts.Count == 0)
            {
                problems.Add($"Provider '{provider.Name}' is enabled but lists no effort level.");
            }

            foreach (var token in provider.Models.Concat(provider.Efforts).Where(token => !Token().IsMatch(token)))
            {
                problems.Add($"'{token}' on provider '{provider.Name}' is not a valid model or effort name.");
            }
        }

        foreach (var tier in catalog.Tiers ?? [])
        {
            if (Contract.Tiers.Rank(tier.Key) < 0)
            {
                problems.Add($"'{tier.Key}' is not a tier. Tiers are {string.Join(", ", Contract.Tiers.All)}.");
            }

            foreach (var candidate in tier.Candidates)
            {
                if (catalog.Check(candidate.Provider, candidate.Model, candidate.Effort) is { } reason)
                {
                    problems.Add($"{tier.Key}: {reason}");
                }
            }
        }

        return problems;
    }

    internal async Task SeedAsync(DbSession session, IReadOnlyList<AgentProfileSnapshot> team)
    {
        if (await session.ScalarAsync<long?>("SELECT MAX(version) FROM pool_versions") is not null)
        {
            return;
        }

        var catalog = new PoolCatalog(providers.Providers
            .Select(name =>
            {
                var used = team.Where(agent => string.Equals(agent.Provider, name, StringComparison.OrdinalIgnoreCase)).ToList();
                var models = DefaultModels(name).Concat(used.Select(agent => agent.Model)).ToList();
                var efforts = DefaultEfforts.Concat(used.Select(agent => agent.Effort)).ToList();
                var enabled = used.Count > 0 || (name is not "scripted" && models.Count > 0);
                return new PoolProvider(name, enabled, Distinct(models), Distinct(efforts));
            })
            .ToList());

        var tiers = Contract.Tiers.All
            .Select(key => new PoolTier(
                key,
                team.Where(agent => Contract.Tiers.DefaultFor(agent.RoleKey).Default == key)
                    .Select(agent => new TierCandidate(agent.Provider, agent.Model, agent.Effort))
                    .DistinctBy(candidate => (candidate.Provider, candidate.Model, candidate.Effort))
                    .ToList()))
            .ToList();

        await InsertAsync(session, 1, Labels.WorkflowEngine, catalog with { Tiers = tiers });
    }

    private static IEnumerable<string> DefaultModels(string provider) => provider.ToLowerInvariant() switch
    {
        "claude" => ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5", "claude-fable-5-2"],
        "codex" => ["gpt-6.2-sol", "gpt-6.1-sol"],
        "gemini" => ["gemini-4-neon", "gemini-4-hydrogen", "gemini-4-carbon"],
        _ => [],
    };

    private async Task<PoolVersion> InsertAsync(DbSession session, long version, string actor, PoolCatalog catalog)
    {
        var created = new PoolVersion(version, clock.GetUtcNow(), actor, catalog);
        await session.ExecuteAsync(
            "INSERT INTO pool_versions (version, created_at, actor, catalog_json) VALUES (@Version, @CreatedAt, @Actor, @Catalog)",
            new { created.Version, created.CreatedAt, created.Actor, Catalog = EngineJson.Serialize(created.Catalog) });
        return created;
    }

    private static List<string> Distinct(IEnumerable<string>? values) =>
        (values ?? []).Select(value => (value ?? string.Empty).Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static PoolVersion Map(SqliteDataReader reader) => new(
        reader.Number("version"),
        reader.Time("created_at"),
        reader.Required("actor"),
        EngineJson.Deserialize<PoolCatalog>(reader.Required("catalog_json"))!);

    private static QuotaSnapshot MapQuota(SqliteDataReader reader) => new(
        reader.Required("provider"),
        reader.Time("captured_at"),
        EngineJson.Deserialize<QuotaWindow>(reader.Text("five_hour_json")),
        EngineJson.Deserialize<QuotaWindow>(reader.Text("weekly_json")),
        reader.Enum<UsageProvenance>("provenance"),
        reader.Text("detail"));
}

internal sealed class PoolSeed(Pool pool, ITeamDirectory team) : ISeed
{
    public int Order => 10;

    public Task SeedAsync(DbSession session, CancellationToken cancellationToken) => pool.SeedAsync(session, team.SeedProfiles());
}
