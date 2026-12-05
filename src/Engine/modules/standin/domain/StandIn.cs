using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.StandIn.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.StandIn.Domain;

internal sealed class StandInDesk(IJobScheduler jobs, EngineOptions options, TimeProvider clock)
    : IStandIn,
      IEventListener<DecisionRequested>,
      IEventListener<AlertRaised>
{
    public const string JobKind = "standin";
    public const string DecisionSubject = "decision";
    public const string AlertSubject = "alert";

    public const int MaxResumesPerRun = 2;

    public bool Enabled => options.StandIn is not null;

    public string Label => options.StandIn is { } standIn ? $"{standIn.Label} · {standIn.Model}" : "Operator stand-in";

    public Task HandleAsync(DbSession session, DecisionRequested engineEvent) => QueueAsync(session, engineEvent.RunId, DecisionSubject, engineEvent.DecisionId);

    public Task HandleAsync(DbSession session, AlertRaised engineEvent) => QueueAsync(session, engineEvent.RunId, AlertSubject, engineEvent.AlertId);

    public Task<IReadOnlyList<StandInRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM standin_answers WHERE run_id = @RunId ORDER BY created_at", Map, new { RunId = runId });

    public Task<IReadOnlyList<StandInRecord>> RecentAsync(DbSession session, int limit) =>
        session.QueryAsync("SELECT * FROM standin_answers ORDER BY created_at DESC LIMIT @Limit", Map, new { Limit = Math.Clamp(limit, 1, 200) });

    internal static Task<StandInRecord?> GetAsync(DbSession session, string id) =>
        session.SingleAsync("SELECT * FROM standin_answers WHERE id = @Id", Map, new { Id = id });

    internal static async Task<int> ResumesAsync(DbSession session, string runId) =>
        (int)(await session.ScalarAsync<long?>(
            "SELECT COUNT(*) FROM standin_answers WHERE run_id = @RunId AND subject_kind = @Kind AND status = @Status",
            new { RunId = runId, Kind = AlertSubject, Status = StandInStatus.Applied }) ?? 0);

    internal Task FinishAsync(DbSession session, string id, StandInStatus status, StandInAnswer? answer, string? outcome, string? error) =>
        session.ExecuteAsync(
            """
            UPDATE standin_answers SET status = @Status, direction = @Direction, choice = @Choice, rationale = @Rationale,
                sources_json = @Sources, confidence = @Confidence, needs_real_nhta = @NeedsOperator, why_real_nhta = @OperatorQuestion,
                outcome = @Outcome, error = @Error, answered_at = @Now
            WHERE id = @Id
            """,
            new
            {
                Id = id,
                Status = status,
                Direction = answer?.Direction,
                Choice = answer?.Choice,
                Rationale = answer?.Rationale,
                Sources = EngineJson.Serialize(answer?.Sources ?? []),
                Confidence = answer?.Confidence,
                NeedsOperator = answer?.NeedsOperator ?? false,
                OperatorQuestion = answer?.OperatorQuestion,
                Outcome = outcome,
                Error = error,
                Now = clock.GetUtcNow(),
            });

    internal static bool NeedsDirection(AlertRecord alert) =>
    alert.Kind is AlertKind.Conflict or AlertKind.UpstreamRework
    || (alert.Kind == AlertKind.Blocker
        && (alert.CauseKey.StartsWith("goal:", StringComparison.Ordinal) || alert.CauseKey.StartsWith("findings:", StringComparison.Ordinal)));

    private async Task QueueAsync(DbSession session, string runId, string kind, string subjectId)
    {
        if (options.StandIn is null)
        {
            return;
        }

        var id = Ids.New("sti");
        var inserted = await session.ExecuteAsync(
            """
            INSERT OR IGNORE INTO standin_answers (id, run_id, subject_kind, subject_id, status, created_at)
            VALUES (@Id, @RunId, @Kind, @SubjectId, @Status, @Now)
            """,
            new { Id = id, RunId = runId, Kind = kind, SubjectId = subjectId, Status = StandInStatus.Pending, Now = clock.GetUtcNow() });
        if (inserted > 0)
        {
            await jobs.EnqueueAsync(session, runId, JobKind, id);
        }
    }

    private static StandInRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("subject_kind"),
        reader.Required("subject_id"),
        reader.Enum<StandInStatus>("status"),
        reader.Text("direction"),
        reader.Text("choice"),
        reader.Text("rationale"),
        EngineJson.Deserialize<List<string>>(reader.Text("sources_json")) ?? [],
        reader.Text("confidence"),
        reader.Bool("needs_real_nhta"),
        reader.Text("why_real_nhta"),
        reader.Text("outcome"),
        reader.Text("error"),
        reader.Time("created_at"),
        reader.NullableTime("answered_at"));
}

internal sealed class StandInJobHandler(
    StandInDesk desk,
    IOperatorStandIn standIn,
    IDecisions decisions,
    IAlerts alerts,
    IRuns runs,
    IUsage usage,
    IEventBus events,
    EngineOptions options)
    : JobHandler<StandInJobInput, StandInReply>
{
    public override string Kind => StandInDesk.JobKind;

    protected override async Task<StandInJobInput?> PrepareAsync(DbSession session, Job job)
    {
        var record = await StandInDesk.GetAsync(session, job.RefId);
        if (record is null || record.Status != StandInStatus.Pending || options.StandIn is not { } settings)
        {
            return null;
        }

        var run = await runs.GetAsync(session, record.RunId);
        var work = run?.WorkLabel ?? record.RunId;
        StandInRequest Request(string kind, string question, string context, IReadOnlyList<string> offered, string? recommendation) =>
            new(record.Id, kind, work, question, context, offered, recommendation, settings.Provider, settings.Model, settings.Effort, settings.KnowledgeDirectory);

        if (record.SubjectKind == StandInDesk.DecisionSubject)
        {
            var decision = await decisions.GetAsync(session, record.SubjectId);
            if (decision is null || decision.Status != DecisionStatus.Pending)
            {
                await desk.FinishAsync(session, record.Id, StandInStatus.Failed, null, null, "The decision was already made.");
                return null;
            }

            var context = $"Asked by {decision.RequestedBy} at stage {decision.StageNumber} ({decision.StageKey}).\nReason: {decision.Reason}\nIf not decided: {decision.WaitingWork} waits. Consequence: {decision.Consequence}";
            return new StandInJobInput(Request(StandInDesk.DecisionSubject, decision.Question, context, decision.Options, decision.Recommendation), decision.AttemptId, decision.StageKey);
        }

        var alert = await alerts.GetAsync(session, record.SubjectId);
        if (alert is null || alert.Status != AlertStatus.Open)
        {
            await desk.FinishAsync(session, record.Id, StandInStatus.Failed, null, null, "The alert was already resolved.");
            return null;
        }

        var alertContext = $"Alert kind: {alert.Kind}. Cause: {alert.CauseKey}. Parties: {alert.Parties}.\nEvidence:\n{alert.Evidence}\nImpact: {alert.Impact}\nAction needed: {alert.ActionNeeded}";
        if (!StandInDesk.NeedsDirection(alert))
        {
            alertContext += "\nThis alert is about permissions, models, or the environment. Give advice only; the operator decides any permission or access.";
        }

        return new StandInJobInput(Request(StandInDesk.AlertSubject, alert.Title, alertContext, [], null), null, alert.RootStage);
    }

    protected override Task<StandInReply> ExecuteAsync(StandInJobInput input, CancellationToken cancellationToken) =>
        standIn.AnswerAsync(input.Request, cancellationToken);

    protected override async Task CompleteAsync(DbSession session, Job job, StandInJobInput input, StandInReply output)
    {
        var record = await StandInDesk.GetAsync(session, job.RefId);
        if (record is null || record.Status != StandInStatus.Pending)
        {
            return;
        }

        await usage.RecordAsync(session, record.RunId, input.AttemptId, input.StageKey, desk.Label, output.Usage);
        if (output.Answer is not { } answer)
        {
            await desk.FinishAsync(session, record.Id, StandInStatus.Failed, null, null, output.Error ?? "No answer.");
            return;
        }

        var (status, outcome) = record.SubjectKind == StandInDesk.DecisionSubject
            ? await ApplyDecisionAsync(session, record, answer)
            : await ApplyAlertAsync(session, record, answer);
        await desk.FinishAsync(session, record.Id, status, answer, outcome, null);
    }

    public override Task AbandonAsync(DbSession session, Job job, string reason) =>
        desk.FinishAsync(session, job.RefId, StandInStatus.Failed, null, null, reason);

    private async Task<(StandInStatus Status, string Outcome)> ApplyDecisionAsync(DbSession session, StandInRecord record, StandInAnswer answer)
    {
        var decision = await decisions.GetAsync(session, record.SubjectId);
        if (decision is null || decision.Status != DecisionStatus.Pending)
        {
            return (StandInStatus.Advice, "the operator decided before the stand-in answered.");
        }

        if (options.StandIn is { AllowDecisionAutoApply: false })
        {
            return (StandInStatus.Advice, "Advice only: business and requirement decisions wait for team confirmation.");
        }

        if (Hold(answer) is { } reason)
        {
            return (StandInStatus.Advice, reason);
        }

        if (answer.Choice is null)
        {
            return (StandInStatus.Advice, "The stand-in gave no choice. The decision waits for the operator.");
        }

        await decisions.DecideAsync(session, decision.Id, answer.Choice, answer.Direction, desk.Label);
        return (StandInStatus.Applied, $"Decided: {answer.Choice}");
    }

    private async Task<(StandInStatus Status, string Outcome)> ApplyAlertAsync(DbSession session, StandInRecord record, StandInAnswer answer)
    {
        var alert = await alerts.GetAsync(session, record.SubjectId);
        if (alert is null || alert.Status != AlertStatus.Open)
        {
            return (StandInStatus.Advice, "The alert was resolved before the stand-in answered.");
        }

        if (!StandInDesk.NeedsDirection(alert))
        {
            return (StandInStatus.Advice, "Advice only: permission, model, and environment alerts wait for the operator.");
        }

        if (Hold(answer) is { } reason)
        {
            return (StandInStatus.Advice, reason);
        }

        var run = await runs.GetAsync(session, alert.RunId);
        if (run is null || run.State != RunState.Blocked)
        {
            return (StandInStatus.Advice, "The run is not blocked, so the direction is advice for the operator.");
        }

        if (await StandInDesk.ResumesAsync(session, run.Id) >= StandInDesk.MaxResumesPerRun)
        {
            return (StandInStatus.Advice, $"The stand-in already resumed this run {StandInDesk.MaxResumesPerRun} times. It waits for the operator.");
        }

        await alerts.ResolveAsync(session, alert.Id, desk.Label, $"Resumed with direction: {answer.Direction}");
        await events.PublishAsync(session, new RunResumeRequested(run.Id, desk.Label, answer.Direction));
        return (StandInStatus.Applied, "Run resumed with the stand-in's direction.");
    }

    private string? Hold(StandInAnswer answer) =>
        answer.NeedsOperator ? $"Needs the operator: {answer.OperatorQuestion ?? "the stand-in flagged it."}"
        : options.StandIn is { Apply: false } ? "Advice only: applying stand-in answers is turned off."
        : answer.Confidence == "low" ? "Low confidence. The answer waits for the operator."
        : null;
}

internal sealed record StandInJobInput(StandInRequest Request, string? AttemptId, string? StageKey);
