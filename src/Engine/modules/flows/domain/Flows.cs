using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Flows.Contract;

namespace TokyoWS.Engine.Modules.Flows.Domain;

internal sealed class Flows(Database database, EngineOptions options, TimeProvider clock) : IFlows
{
    public const string ActivateCommand = "activate-flow";
    public const string RollbackCommand = "rollback-flow";

    private readonly ConcurrentDictionary<string, FlowDefinition> definitions = new(StringComparer.Ordinal);
    private FlowDefinition? active;

    public FlowDefinition Active => active ?? throw new InvalidOperationException("The flow is not loaded yet. The engine seeds and loads it at startup.");

    public IReadOnlyList<FlowProblem> Problems => FlowValidator.Validate(Active, staffedRoles: null);

    public FlowDefinition ForVersion(string version) => definitions.TryGetValue(version, out var flow) ? flow : Active;

    public Task RecordActiveVersionAsync(DbSession session) => Task.CompletedTask;

    public IReadOnlyList<FlowProblem> Validate(FlowDefinition definition, IReadOnlySet<string> staffedRoles) =>
        FlowValidator.Validate(FlowLoader.Versioned(definition), staffedRoles);

    public async Task<FlowView> ViewAsync(DbSession session)
    {
        var history = await session.QueryAsync(
            """
            SELECT r.revision, r.version, v.flow_key, r.created_at, r.actor, r.notes, r.rolled_back_from
            FROM flow_revisions r JOIN flow_versions v ON v.version = r.version ORDER BY r.revision DESC LIMIT 20
            """,
            MapRevision);
        return new FlowView(Active, Problems, history.Count == 0 ? 0 : history[0].Revision, history);
    }

    public Task<VersionResult<FlowView>> ActivateAsync(ActivateFlowCommand command, IReadOnlySet<string> staffedRoles, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, ActivateCommand, command with { RequestId = string.Empty }, async session =>
        {
            var conflict = await CheckRevisionAsync(session, command.ExpectedRevision);
            if (conflict is not null)
            {
                return conflict;
            }

            var flow = FlowLoader.Versioned(command.Definition);
            var problems = FlowValidator.Validate(flow, staffedRoles);
            if (problems.Count > 0)
            {
                return VersionResult.Fail<FlowView>(ControlErrorKind.Invalid, "The flow cannot be activated.", problems.Select(problem => $"{problem.Subject}: {problem.Message}").ToList());
            }

            await AddRevisionAsync(session, flow, options.OperatorLabel, command.Notes, null);
            return VersionResult.Ok<FlowView>(await ViewAfterAsync(session, flow), $"Flow version {flow.Version} is active for new runs. Active runs keep their flow.");
        }, cancellationToken);

    public Task<VersionResult<FlowView>> RollbackAsync(RollbackFlowCommand command, IReadOnlySet<string> staffedRoles, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, RollbackCommand, command with { RequestId = string.Empty }, async session =>
        {
            var conflict = await CheckRevisionAsync(session, command.ExpectedRevision);
            if (conflict is not null)
            {
                return conflict;
            }

            var version = await session.ScalarAsync<string>("SELECT version FROM flow_revisions WHERE revision = @Revision", new { Revision = command.ToRevision });
            if (version is null)
            {
                return VersionResult.Fail<FlowView>(ControlErrorKind.NotFound, $"Flow revision {command.ToRevision} was not found.");
            }

            var flow = await LoadAsync(session, version);
            var problems = FlowValidator.Validate(flow, staffedRoles);
            if (problems.Count > 0)
            {
                return VersionResult.Fail<FlowView>(ControlErrorKind.Invalid, $"Revision {command.ToRevision} no longer fits the team.", problems.Select(problem => $"{problem.Subject}: {problem.Message}").ToList());
            }

            await AddRevisionAsync(session, flow, options.OperatorLabel, command.Notes ?? $"Rolled back to revision {command.ToRevision}.", command.ToRevision);
            return VersionResult.Ok<FlowView>(await ViewAfterAsync(session, flow), $"Rolled back to revision {command.ToRevision} (flow version {flow.Version}).");
        }, cancellationToken);

    internal async Task SeedAsync(DbSession session)
    {
        if (await session.ScalarAsync<long?>("SELECT MAX(revision) FROM flow_revisions") is null)
        {
            await AddRevisionAsync(session, FlowLoader.Parse(options.FlowJson), Labels.WorkflowEngine, "Seeded from the default flow.", null);
        }

        foreach (var (version, definition) in await session.QueryAsync("SELECT version, definition FROM flow_versions", reader => (reader.Required("version"), reader.Required("definition"))))
        {
            definitions[version] = EngineJson.Deserialize<FlowDefinition>(definition)!;
        }

        var current = await session.ScalarAsync<string>("SELECT version FROM flow_revisions ORDER BY revision DESC LIMIT 1");
        active = definitions[current!];
    }

    private static async Task<VersionResult<FlowView>?> CheckRevisionAsync(DbSession session, long expected)
    {
        var current = await session.ScalarAsync<long?>("SELECT MAX(revision) FROM flow_revisions") ?? 0;
        return current == expected
            ? null
            : VersionResult.Fail<FlowView>(ControlErrorKind.Conflict, $"The flow changed since you loaded it (now revision {current}). Refresh and try again.");
    }

    private async Task AddRevisionAsync(DbSession session, FlowDefinition flow, string actor, string? notes, long? rolledBackFrom)
    {
        var now = clock.GetUtcNow();
        await session.ExecuteAsync(
            "INSERT OR IGNORE INTO flow_versions (version, flow_key, definition, recorded_at) VALUES (@Version, @Key, @Definition, @At)",
            new { flow.Version, flow.Key, Definition = EngineJson.Serialize(flow), At = now });
        await session.ExecuteAsync(
            "INSERT INTO flow_revisions (revision, version, created_at, actor, notes, rolled_back_from) VALUES ((SELECT COALESCE(MAX(revision), 0) + 1 FROM flow_revisions), @Version, @At, @Actor, @Notes, @From)",
            new { flow.Version, At = now, Actor = actor, Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), From = rolledBackFrom });

        definitions[flow.Version] = flow;
        session.AfterCommit.Add(() => active = flow);
        if (active is null)
        {
            active = flow;
        }
    }

    private async Task<FlowDefinition> LoadAsync(DbSession session, string version)
    {
        if (definitions.TryGetValue(version, out var cached))
        {
            return cached;
        }

        var json = await session.ScalarAsync<string>("SELECT definition FROM flow_versions WHERE version = @Version", new { Version = version });
        var flow = EngineJson.Deserialize<FlowDefinition>(json)!;
        definitions[version] = flow;
        return flow;
    }

    private async Task<FlowView> ViewAfterAsync(DbSession session, FlowDefinition flow)
    {
        var view = await ViewAsync(session);
        return view with { Active = flow, Problems = FlowValidator.Validate(flow, null) };
    }

    private static FlowRevision MapRevision(SqliteDataReader reader) => new(
        reader.Number("revision"),
        reader.Required("version"),
        reader.Required("flow_key"),
        reader.Time("created_at"),
        reader.Required("actor"),
        reader.Text("notes"),
        reader.NullableLong("rolled_back_from"));
}

internal sealed class FlowsSeed(Flows flows) : ISeed
{
    public int Order => 5;

    public Task SeedAsync(DbSession session, CancellationToken cancellationToken) => flows.SeedAsync(session);
}
