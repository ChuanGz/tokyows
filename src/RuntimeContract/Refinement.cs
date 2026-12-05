namespace TokyoWS.Runtime.Contract;

public sealed record RefinementRequest(
    string RefinementId,
    string IssueKey,
    string WorkItem,
    IReadOnlyList<ContextSection> Context,
    AgentProfileSnapshot? Agent = null,
    IReadOnlyList<SkillSnapshot>? Skills = null,
    string? Model = null,
    string? Effort = null);

public static class RefinementVerdicts
{
    public const string Ready = "ready";
    public const string NeedsWork = "needs-work";
    public const string NotReady = "not-ready";

    public static readonly IReadOnlyList<string> All = [Ready, NeedsWork, NotReady];
}

public static class RefinementCategories
{
    public static readonly IReadOnlyList<string> All = ["clarity", "acceptance-criteria", "edge-case", "dependency", "risk", "conflict", "missing-info"];
}

public sealed record RefinementFinding(string Category, string Severity, string Text);

public sealed record RefinementReport(
    string Verdict,
    string Summary,
    IReadOnlyList<RefinementFinding> Findings,
    IReadOnlyList<string> QuestionsForPo,
    IReadOnlyList<string> SuggestedCriteria);

public sealed record RefinementReply(RefinementReport? Report, string? Error, string Model, string Effort, IReadOnlyList<UsageRecord> Usage);

public interface IRefinementAnalyst
{
    Task<RefinementReply> RefineAsync(RefinementRequest request, CancellationToken cancellationToken);
}
