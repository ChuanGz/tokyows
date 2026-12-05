using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Connections.Contract;

namespace TokyoWS.Engine.Modules.Connections.Domain;

internal sealed class Connections(Database database, IConnectionProbe probe, EngineOptions options, TimeProvider clock) : IConnections
{
    public const string SaveCommand = "save-domain-rules";

    public async Task<DomainProfile> CurrentAsync(DbSession session) =>
        await session.SingleAsync("SELECT version, created_at, actor, notes, profile_json FROM connection_versions ORDER BY version DESC LIMIT 1", Map)
        ?? throw new InvalidOperationException("The domain rules have no version. The engine seeds version 1 at startup.");

    public async Task<ConnectionsView> ViewAsync(DbSession session)
    {
        var history = await session.QueryAsync(
            "SELECT version, created_at, actor, notes, profile_json FROM connection_versions ORDER BY version DESC LIMIT 20",
            reader =>
            {
                var profile = Map(reader);
                return new DomainProfileSummary(profile.Version, profile.CreatedAt, profile.Actor, profile.Notes, profile.Domains.Count);
            });
        return new ConnectionsView(probe.Describe(), await CurrentAsync(session), history);
    }

    public Task<VersionResult<DomainProfile>> SaveAsync(SaveDomainRulesCommand command, CancellationToken cancellationToken)
    {
        if (probe.ContainsSecret(EngineJson.Serialize(command)))
        {
            return Task.FromResult(VersionResult.Fail<DomainProfile>(
                ControlErrorKind.Invalid,
                "The domain rules contain a configured token value. Remove it; tokens belong only in environment variables."));
        }

        return Receipts.OnceAsync(database, clock, command.RequestId, SaveCommand, command with { RequestId = string.Empty }, async session =>
        {
            var current = await CurrentAsync(session);
            if (current.Version != command.ExpectedVersion)
            {
                return VersionResult.Fail<DomainProfile>(ControlErrorKind.Conflict, $"The domain rules changed since you loaded them (now version {current.Version}). Refresh and try again.");
            }

            var domains = DomainRulesValidator.Normalize(command.Domains);
            var problems = DomainRulesValidator.Validate(domains, Repositories());
            if (problems.Count > 0)
            {
                return VersionResult.Fail<DomainProfile>(ControlErrorKind.Invalid, "The domain rules have problems.", problems);
            }

            var saved = await InsertAsync(session, current.Version + 1, options.OperatorLabel, string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim(), domains);
            return VersionResult.Ok<DomainProfile>(saved, $"Domain rules version {saved.Version} saved.");
        }, cancellationToken);
    }

    public Task<ProbeResult> ProbeAsync(string name, CancellationToken cancellationToken) => probe.ProbeAsync(name, cancellationToken);

    internal async Task SeedAsync(DbSession session, CancellationToken cancellationToken)
    {
        if (await session.ScalarAsync<long?>("SELECT MAX(version) FROM connection_versions") is not null)
        {
            return;
        }

        IReadOnlyList<DomainRule> domains = [];
        if (options.DomainRulesFile is { } file && File.Exists(file))
        {
            var loaded = DomainRulesValidator.Normalize(EngineJson.Deserialize<DomainRulesFile>(await File.ReadAllTextAsync(file, cancellationToken))?.Domains);
            var problems = DomainRulesValidator.Validate(loaded, Repositories());
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"{file} has problems: {string.Join(" ", problems)}");
            }

            domains = loaded;
        }

        await InsertAsync(session, 1, Labels.WorkflowEngine, null, domains);
    }

    private List<string> Repositories() =>
        probe.Describe().Where(connection => connection.Kind == ConnectionKind.Repository).Select(connection => connection.Name).ToList();

    private async Task<DomainProfile> InsertAsync(DbSession session, long version, string actor, string? notes, IReadOnlyList<DomainRule> domains)
    {
        var created = new DomainProfile(version, clock.GetUtcNow(), actor, notes, domains);
        await session.ExecuteAsync(
            "INSERT INTO connection_versions (version, created_at, actor, notes, profile_json) VALUES (@Version, @CreatedAt, @Actor, @Notes, @Profile)",
            new { created.Version, created.CreatedAt, created.Actor, created.Notes, Profile = EngineJson.Serialize(created.Domains) });
        return created;
    }

    private static DomainProfile Map(SqliteDataReader reader) => new(
        reader.Number("version"),
        reader.Time("created_at"),
        reader.Required("actor"),
        reader.Text("notes"),
        EngineJson.Deserialize<List<DomainRule>>(reader.Required("profile_json")) ?? []);

    private sealed record DomainRulesFile(IReadOnlyList<DomainRule>? Domains);
}

internal sealed class ConnectionsSeed(Connections connections) : ISeed
{
    public int Order => 30;

    public Task SeedAsync(DbSession session, CancellationToken cancellationToken) => connections.SeedAsync(session, cancellationToken);
}
