using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;

namespace TokyoWS.Engine.Modules.Lessons.Domain;

internal sealed class Lessons(IRuns runs, IDecisions decisions, IEscalations escalations, IEventBus events, TimeProvider clock)
    : ILessons,
      IEventListener<DecisionMade>,
      IEventListener<GateDecided>,
      IEventListener<AdviceFeedbackRecorded>
{
    internal const string Columns = "id, run_id, work_label, stage_key, kind, situation, lesson, reason, source_id, recorded_by, created_at";

    public Task<IReadOnlyList<LessonRecord>> ListAsync(DbSession session, int limit) =>
        session.QueryAsync($"SELECT {Columns} FROM lessons ORDER BY created_at DESC, id DESC LIMIT @Limit", Map, new { Limit = limit });

    public Task<IReadOnlyList<LessonRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync($"SELECT {Columns} FROM lessons WHERE run_id = @RunId ORDER BY created_at, id", Map, new { RunId = runId });

    public Task<IReadOnlyList<LessonRecord>> RelevantAsync(DbSession session, string runId, string stageKey, int limit) =>
        session.QueryAsync(
            $"SELECT {Columns} FROM lessons WHERE run_id <> @RunId AND (stage_key = @StageKey OR kind = @Correction) ORDER BY created_at DESC, id DESC LIMIT @Limit",
            Map,
            new { RunId = runId, StageKey = stageKey, Correction = LessonKinds.Correction, Limit = limit });

    public async Task HandleAsync(DbSession session, DecisionMade engineEvent)
    {
        var decision = await decisions.GetAsync(session, engineEvent.DecisionId);
        if (decision is null)
        {
            return;
        }

        var others = decision.Options.Where(option => !string.Equals(option, engineEvent.Choice, StringComparison.OrdinalIgnoreCase)).ToList();
        var reason = engineEvent.Note
            ?? (others.Count == 0 ? "The operator made this decision." : $"The operator chose this over: {string.Join("; ", others)}.");
        await RecordAsync(session, engineEvent.RunId, engineEvent.StageKey, LessonKinds.Decision, decision.Question, engineEvent.Choice, reason, engineEvent.DecisionId, engineEvent.ActorLabel);
    }

    public async Task HandleAsync(DbSession session, GateDecided engineEvent)
    {
        if (engineEvent.Approved || string.IsNullOrWhiteSpace(engineEvent.Reason))
        {
            return;
        }

        await RecordAsync(
            session,
            engineEvent.RunId,
            engineEvent.StageKey,
            LessonKinds.ChangeRequest,
            $"The operator reviewed the {engineEvent.GateKey.Replace('-', ' ')} and asked for changes.",
            engineEvent.Reason,
            "Work was sent back at this gate. Apply this before asking for approval again.",
            engineEvent.GateId,
            engineEvent.ActorLabel);
    }

    public async Task HandleAsync(DbSession session, AdviceFeedbackRecorded engineEvent)
    {
        var guidance = await escalations.GetAsync(session, engineEvent.GuidanceId);
        if (guidance?.Reply is not { } reply)
        {
            return;
        }

        var corrected = engineEvent.Verdict == "corrected" && !string.IsNullOrWhiteSpace(engineEvent.Note);
        var situation = $"{guidance.RequesterLabel} asked for guidance in {guidance.StageName}: {guidance.Question}";
        await RecordAsync(
            session,
            engineEvent.RunId,
            guidance.StageKey,
            corrected ? LessonKinds.Correction : LessonKinds.ConfirmedAdvice,
            situation,
            corrected ? engineEvent.Note! : reply.RecommendedNextStep,
            corrected
                ? $"The operator corrected the Team Lead's advice: {Prose.Sentence(reply.RecommendedNextStep)}"
                : engineEvent.Note ?? "The operator confirmed the Team Lead's advice.",
            engineEvent.GuidanceId,
            engineEvent.ActorLabel);
    }

    private async Task RecordAsync(DbSession session, string runId, string stageKey, string kind, string situation, string lesson, string reason, string sourceId, string actorLabel)
    {
        var workLabel = (await runs.GetAsync(session, runId))?.WorkLabel ?? runId;
        var now = clock.GetUtcNow();
        var existing = await session.ScalarAsync<string>("SELECT id FROM lessons WHERE source_id = @SourceId", new { SourceId = sourceId });
        var id = existing ?? Ids.New("lsn");
        var values = new
        {
            Id = id,
            RunId = runId,
            WorkLabel = workLabel,
            StageKey = stageKey,
            Kind = kind,
            Situation = situation.Trim(),
            Lesson = lesson.Trim(),
            Reason = reason.Trim(),
            SourceId = sourceId,
            RecordedBy = actorLabel,
            Now = now,
        };
        await session.ExecuteAsync(
            existing is null
                ? $"INSERT INTO lessons ({Columns}) VALUES (@Id, @RunId, @WorkLabel, @StageKey, @Kind, @Situation, @Lesson, @Reason, @SourceId, @RecordedBy, @Now)"
                : "UPDATE lessons SET kind = @Kind, situation = @Situation, lesson = @Lesson, reason = @Reason, recorded_by = @RecordedBy, created_at = @Now WHERE id = @Id",
            values);
        await events.PublishAsync(session, new LessonRecorded(runId, id, kind, stageKey, values.Lesson, actorLabel));
    }

    internal static LessonRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("work_label"),
        reader.Required("stage_key"),
        reader.Required("kind"),
        reader.Required("situation"),
        reader.Required("lesson"),
        reader.Required("reason"),
        reader.Required("source_id"),
        reader.Required("recorded_by"),
        reader.Time("created_at"));
}

internal sealed class LessonsKnowledgeSource(Database database) : IKnowledgeSource
{
    private const int Recent = 200;

    public string Source => "Team lessons";

    public async Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await using var session = await database.ReadAsync(cancellationToken);
        var lessons = await session.QueryAsync(
            $"SELECT {Lessons.Columns} FROM lessons ORDER BY created_at DESC, id DESC LIMIT @Limit",
            Lessons.Map,
            new { Limit = Recent });
        IReadOnlyList<KnowledgeHit> hits = lessons
            .Where(lesson => terms.All(term => $"{lesson.Situation} {lesson.Lesson} {lesson.Reason} {lesson.WorkLabel}".Contains(term, StringComparison.OrdinalIgnoreCase)))
            .Take(limit)
            .Select(lesson => new KnowledgeHit(Source, $"{lesson.WorkLabel} · {lesson.Kind.Replace('-', ' ')}", $"{lesson.Situation} → {lesson.Lesson}", null, lesson.CreatedAt))
            .ToList();
        return ConnectorResult.Ok(hits);
    }
}
