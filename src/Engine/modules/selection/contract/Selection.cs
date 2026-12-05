using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Selection.Contract;

public enum ExecutionOutcome
{
    Success,
    QuotaExceeded,
    ProviderUnavailable,
    TransientError,
    PermissionDenied,
    NeedsDecision,
    TechnicalFailure,
    NoModelAvailable,
}

public sealed record ModelSelection(
    string AttemptId,
    string RunId,
    string RoleKey,
    string? Tier,
    string Provider,
    string Model,
    string Effort,
    string Scope,
    string Reason,
    ExecutionOutcome? Outcome,
    DateTimeOffset CreatedAt);

public sealed record SelectionChoice(AgentProfileSnapshot? Agent, string? Problem);

public interface ISelection
{
    Task<SelectionChoice> SelectAsync(DbSession session, string runId, string attemptId, string goalKey, AgentProfileSnapshot pinned, CancellationToken cancellationToken);

    Task<ExecutionOutcome> RecordOutcomeAsync(DbSession session, string attemptId, string stageKey, AttemptResult result);

    Task<IReadOnlyList<ModelSelection>> ForRunAsync(DbSession session, string runId);
}
