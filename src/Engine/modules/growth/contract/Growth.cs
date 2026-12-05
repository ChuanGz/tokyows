using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Growth.Contract;

public static class GrowthTargets
{
    public const string Agent = "agent";
    public const string Skill = "skill";
    public const string Flow = "flow";

    public static readonly IReadOnlyList<string> All = [Agent, Skill, Flow];
}

public static class SignalKinds
{
    public const string RecurringFailure = "recurring-failure";

    public const string UpstreamRework = "upstream-rework";

    public const string TeamLeadCorrection = "team-lead-correction";
}

public sealed record GrowthSignal(
    string Key,
    string Kind,
    string Subject,
    int Count,
    IReadOnlyList<string> RunIds,
    IReadOnlyList<string> Examples,
    string SuggestedTargetKind,
    string SuggestedTargetId);

public enum ProposalStatus
{
    Draft,
    Evaluating,
    Evaluated,
    EvaluationFailed,
    Approved,
    Active,
    RolledBack,
    Rejected,
}

public sealed record ProposalChange(string? Instructions = null, AgentProfileSnapshot? Agent = null, FlowDefinition? Flow = null);

public sealed record ProposalEvaluation(EvaluationResult? Result, string? Error, long InputTokens, long OutputTokens, DateTimeOffset EvaluatedAt);

public sealed record ReplayCaseResult(
    string RunId,
    string WorkKey,
    bool BaselinePassed,
    bool CandidatePassed,
    int BaselineReworks,
    int CandidateReworks,
    long TokenDelta);

public sealed record ReplaySummary(
    int TotalCases,
    int Improved,
    int Regressed,
    int Unchanged,
    double PassRateBefore,
    double PassRateAfter,
    long NetTokenDelta,
    string Verdict);

public sealed record AdoptionOutcome(int CountBefore, int CountSince, int RunsSince);

public sealed record ProposalRecord(
    string Id,
    string TargetKind,
    string TargetId,
    long BaseVersion,
    string Title,
    string Evidence,
    string? SignalKey,
    ProposalChange Change,
    IReadOnlyList<string> Rubric,
    ProposalStatus Status,
    ProposalEvaluation? Evaluation,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    long? PredecessorVersion,
    long? ActivatedVersion,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? RolledBackAt,
    string? Note,
    long Revision,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    AdoptionOutcome? Adoption = null);

public sealed record CreateProposalCommand(
    string RequestId,
    string TargetKind,
    string TargetId,
    string Title,
    string Evidence,
    ProposalChange Change,
    string? SignalKey = null,
    IReadOnlyList<string>? Rubric = null);

public sealed record ProposalActionCommand(string RequestId, long ExpectedRevision, string? Note = null);

public interface IGrowth
{
    Task<IReadOnlyList<GrowthSignal>> SignalsAsync(DbSession session);

    Task<IReadOnlyList<ProposalRecord>> ListAsync(DbSession session);

    Task<VersionResult<ProposalRecord>> CreateAsync(CreateProposalCommand command, CancellationToken cancellationToken);

    Task<VersionResult<ProposalRecord>> EvaluateAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken);

    Task<VersionResult<ProposalRecord>> ApproveAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken);

    Task<VersionResult<ProposalRecord>> RejectAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken);

    Task<VersionResult<ProposalRecord>> ActivateAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken);

    Task<VersionResult<ProposalRecord>> RollbackAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken);
}
