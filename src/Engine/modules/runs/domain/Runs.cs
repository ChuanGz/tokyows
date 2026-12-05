using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Runs.Contract;

namespace TokyoWS.Engine.Modules.Runs.Domain;

internal sealed class Runs(IEventBus events, TimeProvider clock) : IRuns
{
    private const string Columns = "id, work_item, repository_key, workspace_path, workspace_base, flow_version, team_version, state, stage_key, stage_number, state_reason, revision, started_by, created_at, updated_at, completed_at";

    public async Task<RunRecord> CreateAsync(DbSession session, NewRun run)
    {
        var id = run.Id;
        var now = clock.GetUtcNow();
        await session.ExecuteAsync(
            """
            INSERT INTO runs (id, work_source, work_key, work_item, repository_key, workspace_path, workspace_base, flow_version, team_version, state, revision, started_by, created_at, updated_at)
            VALUES (@Id, @Source, @Key, @WorkItem, @RepositoryKey, @WorkspacePath, @WorkspaceBase, @FlowVersion, @TeamVersion, @State, 1, @StartedBy, @Now, @Now)
            """,
            new
            {
                Id = id,
                Source = run.WorkItem.Reference.Source,
                Key = run.WorkItem.Reference.Key,
                WorkItem = EngineJson.Serialize(run.WorkItem),
                run.RepositoryKey,
                run.WorkspacePath,
                run.WorkspaceBase,
                run.FlowVersion,
                run.TeamVersion,
                State = RunState.Queued,
                run.StartedBy,
                Now = now,
            });

        await events.PublishAsync(session, new RunStarted(id, run.WorkItem.Reference.Key, run.WorkItem.Title, run.StartedBy));
        return (await GetAsync(session, id))!;
    }

    public Task<RunRecord?> GetAsync(DbSession session, string runId) =>
        session.SingleAsync($"SELECT {Columns} FROM runs WHERE id = @RunId", Map, new { RunId = runId });

    public Task<IReadOnlyList<RunRecord>> ListAsync(DbSession session, RunFilter filter) =>
        session.QueryAsync(
            $"SELECT {Columns} FROM runs WHERE (@State IS NULL OR state = @State) ORDER BY created_at DESC LIMIT @Limit",
            Map,
            new { State = filter.State?.ToString(), Limit = Math.Clamp(filter.Limit, 1, 500) });

    public async Task<RunRecord> ChangeStateAsync(DbSession session, string runId, RunState state, string? stageKey, int? stageNumber, string reason, string actorLabel)
    {
        var before = await GetAsync(session, runId) ?? throw new InvalidOperationException($"Run '{runId}' was not found.");
        var now = clock.GetUtcNow();
        await session.ExecuteAsync(
            """
            UPDATE runs SET state = @State, stage_key = @StageKey, stage_number = @StageNumber, state_reason = @Reason,
                revision = revision + 1, updated_at = @Now, completed_at = CASE WHEN @Final THEN @Now ELSE completed_at END
            WHERE id = @RunId
            """,
            new { RunId = runId, State = state, StageKey = stageKey, StageNumber = stageNumber, Reason = reason, Now = now, Final = RunStates.IsFinal(state) });

        await events.PublishAsync(session, new RunStateChanged(runId, before.State, state, stageKey, stageNumber, reason, actorLabel));
        return (await GetAsync(session, runId))!;
    }

    public async Task<RunRecord> BumpRevisionAsync(DbSession session, string runId)
    {
        await session.ExecuteAsync("UPDATE runs SET revision = revision + 1, updated_at = @Now WHERE id = @RunId", new { RunId = runId, Now = clock.GetUtcNow() });
        return await GetAsync(session, runId) ?? throw new InvalidOperationException($"Run '{runId}' was not found.");
    }

    public Task<string?> FindReceiptAsync(DbSession session, string requestId, string command, string inputHash) =>
        Receipts.FindAsync(session, requestId, command, inputHash);

    public Task SaveReceiptAsync(DbSession session, string requestId, string command, string inputHash, string resultJson) =>
        Receipts.SaveAsync(session, requestId, command, inputHash, resultJson, clock.GetUtcNow());

    private static RunRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        EngineJson.Deserialize<WorkItem>(reader.Required("work_item"))!,
        reader.Required("repository_key"),
        reader.Text("workspace_path"),
        reader.Text("workspace_base"),
        reader.Required("flow_version"),
        reader.Required("team_version"),
        reader.Enum<RunState>("state"),
        reader.Text("stage_key"),
        (int?)reader.NullableLong("stage_number"),
        reader.Text("state_reason"),
        reader.Number("revision"),
        reader.Required("started_by"),
        reader.Time("created_at"),
        reader.Time("updated_at"),
        reader.NullableTime("completed_at"));
}
