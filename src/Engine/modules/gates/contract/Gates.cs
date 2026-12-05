using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Gates.Contract;

public static class GateKeys
{
    public const string CompletionConfirmation = "completion-confirmation";
}

public enum GateStatus
{
    Open,
    Approved,
    Rejected,
}

public sealed record GateRecord(
    string Id,
    string RunId,
    string GateKey,
    string StageKey,
    string AttemptId,
    GateStatus Status,
    string Summary,
    DateTimeOffset OpenedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? Reason,
    string? ReworkTarget);

public interface IGates
{
    Task<GateRecord> OpenAsync(DbSession session, string runId, string gateKey, string stageKey, string attemptId, string summary);

    Task<GateRecord?> GetAsync(DbSession session, string gateId);

    Task<IReadOnlyList<GateRecord>> ForRunAsync(DbSession session, string runId);

    Task<IReadOnlyList<GateRecord>> OpenAsync(DbSession session);

    Task<GateRecord> DecideAsync(DbSession session, string gateId, bool approved, string actorLabel, string? reason, string? reworkTarget);
}

public sealed record GateOpened(string RunId, string GateId, string GateKey, string StageKey, string AttemptId, string Summary) : IEngineEvent
{
    public string Type => "gates.opened";
}

public sealed record GateDecided(string RunId, string GateId, string GateKey, string StageKey, string AttemptId, bool Approved, string ActorLabel, string? Reason, string? ReworkTarget) : IEngineEvent
{
    public string Type => "gates.decided";
}
