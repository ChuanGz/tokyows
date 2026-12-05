using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Lessons.Contract;

public static class LessonKinds
{
    public const string Decision = "decision";

    public const string Correction = "correction";

    public const string ConfirmedAdvice = "confirmed-advice";

    public const string ChangeRequest = "change-request";
}

public sealed record LessonRecord(
    string Id,
    string RunId,
    string WorkLabel,
    string StageKey,
    string Kind,
    string Situation,
    string Lesson,
    string Reason,
    string SourceId,
    string RecordedBy,
    DateTimeOffset CreatedAt);

public interface ILessons
{
    Task<IReadOnlyList<LessonRecord>> ListAsync(DbSession session, int limit);

    Task<IReadOnlyList<LessonRecord>> ForRunAsync(DbSession session, string runId);

    Task<IReadOnlyList<LessonRecord>> RelevantAsync(DbSession session, string runId, string stageKey, int limit);
}

public sealed record LessonRecorded(string RunId, string LessonId, string Kind, string StageKey, string Lesson, string RecordedBy) : IEngineEvent
{
    public string Type => "lessons.recorded";
}
