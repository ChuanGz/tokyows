using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Store;

internal sealed class StageStore(TimeProvider clock) : IStages
{
    public static string GoalKey(string runId, string stageKey, int round, string? area) => $"{runId}/{stageKey}/r{round}/{area ?? "main"}";

    public static async Task<int> MaxRoundAsync(DbSession session, string runId, string stageKey) =>
        (int)await session.ScalarAsync<long>("SELECT COALESCE(MAX(round), 0) FROM stage_entries WHERE run_id = @RunId AND stage_key = @StageKey", new { RunId = runId, StageKey = stageKey });

    public Task AddEntryAsync(DbSession session, string runId, string stageKey, int round, string trigger, string reason) =>
        session.ExecuteAsync(
            "INSERT INTO stage_entries (id, run_id, stage_key, round, trigger_kind, reason, created_at) VALUES (@Id, @RunId, @StageKey, @Round, @Trigger, @Reason, @Now)",
            new { Id = Ids.New("ent"), RunId = runId, StageKey = stageKey, Round = round, Trigger = trigger, Reason = reason, Now = clock.GetUtcNow() });

    public static async Task<int> CountReworksAsync(DbSession session, string runId) =>
    (int)await session.ScalarAsync<long>("SELECT COUNT(*) FROM stage_entries WHERE run_id = @RunId AND trigger_kind = @Trigger", new { RunId = runId, Trigger = Triggers.Rework });

    public async Task<string> AddAttemptAsync(DbSession session, string runId, string stageKey, int stageNumber, string stageName, int round, string? area, string roleKey, string agentLabel, string trigger, string? note)
    {
        var id = Ids.New("att");
        await session.ExecuteAsync(
            """
            INSERT INTO stage_attempts (id, run_id, stage_key, stage_number, stage_name, round, area, role_key, agent_label, goal_key, trigger_kind, note, state, created_at)
            VALUES (@Id, @RunId, @StageKey, @StageNumber, @StageName, @Round, @Area, @RoleKey, @AgentLabel, @GoalKey, @Trigger, @Note, @State, @Now)
            """,
            new
            {
                Id = id,
                RunId = runId,
                StageKey = stageKey,
                StageNumber = stageNumber,
                StageName = stageName,
                Round = round,
                Area = area,
                RoleKey = roleKey,
                AgentLabel = agentLabel,
                GoalKey = GoalKey(runId, stageKey, round, area),
                Trigger = trigger,
                Note = note,
                State = AttemptState.Queued,
                Now = clock.GetUtcNow(),
            });
        return id;
    }

    public Task MarkRunningAsync(DbSession session, string attemptId) =>
        session.ExecuteAsync("UPDATE stage_attempts SET state = @State, started_at = @Now WHERE id = @Id", new { Id = attemptId, State = AttemptState.Running, Now = clock.GetUtcNow() });

    public Task FinishAsync(DbSession session, string attemptId, AttemptState state, string summary, AttemptResult result) =>
        session.ExecuteAsync(
            "UPDATE stage_attempts SET state = @State, summary = @Summary, result = @Result, finished_at = @Now WHERE id = @Id",
            new { Id = attemptId, State = state, Summary = summary, Result = EngineJson.Serialize(result), Now = clock.GetUtcNow() });

    public static Task SetStateAsync(DbSession session, string attemptId, AttemptState state) =>
        session.ExecuteAsync("UPDATE stage_attempts SET state = @State WHERE id = @Id", new { Id = attemptId, State = state });

    public Task DiscardQueuedAsync(DbSession session, string runId) =>
    session.ExecuteAsync(
        "UPDATE stage_attempts SET state = @Discarded, finished_at = @Now WHERE run_id = @RunId AND state = @Queued",
        new { RunId = runId, Discarded = AttemptState.Discarded, Queued = AttemptState.Queued, Now = clock.GetUtcNow() });

    public Task<AttemptRecord?> GetAttemptAsync(DbSession session, string attemptId) =>
        session.SingleAsync("SELECT * FROM stage_attempts WHERE id = @Id", Map, new { Id = attemptId });

    public Task<IReadOnlyList<AttemptRecord>> AttemptsAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM stage_attempts WHERE run_id = @RunId ORDER BY created_at, id", Map, new { RunId = runId });

    public static Task<IReadOnlyList<AttemptRecord>> ForGoalAsync(DbSession session, string goalKey) =>
        session.QueryAsync("SELECT * FROM stage_attempts WHERE goal_key = @GoalKey ORDER BY created_at, id", Map, new { GoalKey = goalKey });

    public static async Task<int> CountInGoalAsync(DbSession session, string goalKey, AttemptState state) =>
        (int)await session.ScalarAsync<long>("SELECT COUNT(*) FROM stage_attempts WHERE goal_key = @GoalKey AND state = @State", new { GoalKey = goalKey, State = state });

    public static async Task<IReadOnlyList<AttemptRecord>> LatestPerAreaAsync(DbSession session, string runId, string stageKey, int round)
    {
        var attempts = await session.QueryAsync(
            "SELECT * FROM stage_attempts WHERE run_id = @RunId AND stage_key = @StageKey AND round = @Round ORDER BY created_at, id",
            Map,
            new { RunId = runId, StageKey = stageKey, Round = round });
        return attempts.GroupBy(attempt => attempt.Area ?? string.Empty).Select(group => group.Last()).ToList();
    }

    public static async Task<IReadOnlyList<AttemptRecord>> LatestCompletedOutputAsync(DbSession session, string runId, string stageKey)
    {
        var rounds = await session.QueryAsync(
            "SELECT DISTINCT round FROM stage_attempts WHERE run_id = @RunId AND stage_key = @StageKey AND state = @Completed ORDER BY round DESC",
            reader => (int)reader.Number("round"),
            new { RunId = runId, StageKey = stageKey, Completed = AttemptState.Completed });
        foreach (var round in rounds)
        {
            var latest = await LatestPerAreaAsync(session, runId, stageKey, round);
            var completed = latest.Where(attempt => attempt.State == AttemptState.Completed && attempt.Result is not null).ToList();
            if (completed.Count > 0)
            {
                return completed;
            }
        }

        return [];
    }

    public async Task<IReadOnlyList<AgentActivity>> ActivityAsync(DbSession session)
    {
        var latest = await session.QueryAsync(
            """
            SELECT a.* FROM stage_attempts a
            WHERE a.id = (SELECT b.id FROM stage_attempts b WHERE b.agent_label = a.agent_label ORDER BY b.created_at DESC, b.id DESC LIMIT 1)
            ORDER BY a.agent_label
            """,
            Map);
        return latest
            .Select(attempt => new AgentActivity(
                attempt.AgentLabel,
                attempt.RoleKey,
                attempt.RunId,
                attempt.StageKey,
                attempt.StageNumber,
                attempt.StageName,
                attempt.Area,
                attempt.State,
                attempt.Summary,
                attempt.FinishedAt ?? attempt.StartedAt ?? attempt.CreatedAt))
            .ToList();
    }

    private static AttemptRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("stage_key"),
        (int)reader.Number("stage_number"),
        reader.Required("stage_name"),
        (int)reader.Number("round"),
        reader.Text("area"),
        reader.Required("role_key"),
        reader.Required("agent_label"),
        reader.Required("goal_key"),
        reader.Required("trigger_kind"),
        reader.Text("note"),
        reader.Enum<AttemptState>("state"),
        reader.Text("summary"),
        EngineJson.Deserialize<AttemptResult>(reader.Text("result")),
        reader.Time("created_at"),
        reader.NullableTime("started_at"),
        reader.NullableTime("finished_at"));
}
