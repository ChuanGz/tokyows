using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Alerts.Contract;

public enum AlertKind
{
    Conflict,
    UpstreamRework,
    Blocker,
    Execution,
}

public enum AlertStatus
{
    Open,
    Resolved,
}

public sealed record AlertRecord(
    string Id,
    string RunId,
    string CauseKey,
    AlertKind Kind,
    string Title,
    string Parties,
    string WorkItem,
    string? RootStage,
    string Evidence,
    string Impact,
    string ActionNeeded,
    AlertStatus Status,
    int Occurrences,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? ResolvedBy,
    string? Note);

public sealed record AlertDraft(string RunId, string CauseKey, AlertKind Kind, string Title, string Parties, string WorkItem, string? RootStage, string Evidence, string Impact, string ActionNeeded);

public sealed record UpstreamCount(int Count, bool ThresholdReached);

public interface IAlerts
{
    Task<AlertRecord> RaiseAsync(DbSession session, AlertDraft draft);

    Task<UpstreamCount> CountUpstreamCauseAsync(DbSession session, string runId, string workKey, string rootStage, int threshold);

    Task<AlertRecord?> GetAsync(DbSession session, string alertId);

    Task<IReadOnlyList<AlertRecord>> ForRunAsync(DbSession session, string runId);

    Task<IReadOnlyList<AlertRecord>> OpenAsync(DbSession session);

    Task<AlertRecord> ResolveAsync(DbSession session, string alertId, string actorLabel, string? note);

    Task ResolveOpenAsync(DbSession session, string runId, IReadOnlyCollection<AlertKind> kinds, string actorLabel, string note);
}

public sealed record AlertRaised(string RunId, string AlertId, AlertKind Kind, string Title, string Parties, string? RootStage, string Impact, string ActionNeeded, string Evidence) : IEngineEvent
{
    public string Type => "alerts.raised";
}

public sealed record AlertRepeated(string RunId, string AlertId, int Occurrences, string Evidence) : IEngineEvent
{
    public string Type => "alerts.repeated";
}

public sealed record AlertResolved(string RunId, string AlertId, string ActorLabel, string? Note) : IEngineEvent
{
    public string Type => "alerts.resolved";
}
