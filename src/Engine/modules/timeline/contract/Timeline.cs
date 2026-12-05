using System.Text.Json;
using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Timeline.Contract;

public enum TimelineCategory
{
    Run,
    Stage,
    Work,
    Handoff,
    Human,
    Escalation,
    Alert,
}

public sealed record TimelineEntry(long Seq, DateTimeOffset At, string Type, TimelineCategory Category, string Actor, string Summary, JsonElement Details);

public interface ITimeline
{
    Task<IReadOnlyList<TimelineEntry>> ForRunAsync(DbSession session, string runId, long afterSeq = 0);
}
