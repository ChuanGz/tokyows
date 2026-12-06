namespace TokyoWS.Runtime.Contract;

public enum OutputKind
{
    Analysis,
    Design,
    Implementation,
    Verification,
    Review,
}

public sealed record ContextSection(string Title, string Body);

public sealed record AttemptRequest(
    string RunId,
    string AttemptId,
    int StageNumber,
    string StageKey,
    string StageName,
    string RoleKey,
    OutputKind OutputKind,
    string Goal,
    string Purpose,
    string ExpectedOutput,
    IReadOnlyList<string> Criteria,
    IReadOnlyList<ContextSection> Context,
    string? WorkspacePath,
    string? AssignmentArea,
    AgentProfileSnapshot? Agent = null,
    IReadOnlyList<SkillSnapshot>? Skills = null,
    IReadOnlyList<string>? GrantedDirectories = null);

public enum AttemptStatus
{
    Completed,
    Failed,
    NeedsDecision,
    Errored,
}

public enum RoutePath
{
    Standard,
    EarlyExit,
    TestOnly,
    BlockedEarly,
}

public enum RequestType
{
    Ideas,
    ProposalDecision,
}

public sealed record TraceStep(string Step, string Approach, string? Blocker, string? Diagnosis, string? Evidence);

public sealed record Diagnosis(bool Known, string? Cause, string? RootStageKey, string? Confident, string? Unsure);

public sealed record Handoff(string Goal, string Context, string ExpectedOutput, IReadOnlyList<string> OpenQuestions);

public sealed record CriterionResult(string Criterion, bool Passed, string Evidence);

public sealed record Finding(string Text, string Severity, bool Blocking, string? RootStageKey, string? Criterion);

public enum DecisionKind
{
    Business,
    LastingImpact,
}

public sealed record DecisionRequest(DecisionKind Kind, string Question, string Recommendation, string Reason, string Consequence, IReadOnlyList<string> Options);

public sealed record AgentQuestion(string ToRoleKey, string Question);

public sealed record EvidenceItem(string Kind, string Title, string Content, string Producer);

public static class PermissionKinds
{
    public const string Command = "command";

    public const string Directory = "directory";
}

public sealed record PermissionNeed(string Kind, string Value, string Reason);

public enum UsageProvenance
{
    Reported,
    Estimated,
    Unavailable,
}

public sealed record UsageRecord(
    string CallRef,
    string Provider,
    string Model,
    string? Effort,
    long? InputTokens,
    long? OutputTokens,
    long? CacheReadTokens,
    long? CacheWriteTokens,
    long DurationMs,
    decimal? CostUsd,
    UsageProvenance Provenance);

public sealed record AttemptResult(
    AttemptStatus Status,
    string Summary,
    string Output,
    Handoff? Handoff,
    IReadOnlyList<string> Criteria,
    IReadOnlyList<string> AffectedAreas,
    string? InterfaceReference,
    IReadOnlyList<CriterionResult> CriterionResults,
    IReadOnlyList<Finding> Findings,
    bool? ReadyForCompletion,
    DecisionRequest? Decision,
    IReadOnlyList<TraceStep> Trace,
    Diagnosis? Diagnosis,
    RequestType? RequestType,
    string? UnresolvedQuestion,
    string? Proposal,
    IReadOnlyList<AgentQuestion> Questions,
    IReadOnlyList<EvidenceItem> Evidence,
    IReadOnlyList<UsageRecord> Usage,
    RoutePath? RecommendedPath = null,
    string? RouteReason = null)
{
    public IReadOnlyList<PermissionNeed> PermissionNeeds { get; init; } = [];

    public IReadOnlyList<string> PlannedFiles { get; init; } = [];

    public static AttemptResult Error(string message, IReadOnlyList<UsageRecord>? usage = null) => new(
    AttemptStatus.Errored,
    message,
    string.Empty,
    null,
    [],
    [],
    null,
    [],
    [],
    null,
    null,
    [],
    null,
    null,
    null,
    null,
    [],
    [],
    usage ?? []);
}

public sealed record QuestionRequest(
    string RunId,
    string FromLabel,
    string ToRoleKey,
    string Question,
    IReadOnlyList<ContextSection> Context,
    string? WorkspacePath,
    AgentProfileSnapshot? Agent = null,
    IReadOnlyList<SkillSnapshot>? Skills = null);

public sealed record QuestionAnswer(string Answer, bool Resolved, string? Blocker, IReadOnlyList<UsageRecord> Usage);

public interface IAttemptRunner
{
    Task<AttemptResult> RunAsync(AttemptRequest request, CancellationToken cancellationToken);

    Task<QuestionAnswer> AnswerAsync(QuestionRequest request, CancellationToken cancellationToken);
}
