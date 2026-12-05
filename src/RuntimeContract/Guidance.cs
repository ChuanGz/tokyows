namespace TokyoWS.Runtime.Contract;

public sealed record GuidanceRequest(
    string RunId,
    string RequesterLabel,
    string RequesterRoleKey,
    int StageNumber,
    string StageName,
    string Goal,
    string Purpose,
    string Question,
    RequestType RequestType,
    string? Proposal,
    IReadOnlyList<TraceStep> Trace,
    Diagnosis? Diagnosis,
    AgentProfileSnapshot? Advisor = null,
    IReadOnlyList<SkillSnapshot>? Skills = null,
    IReadOnlyList<string>? Lessons = null);

public sealed record GuidanceOption(int Rank, string Option, string Rationale);

public enum ProposalVerdict
{
    Approve,
    Revise,
    Reject,
}

public sealed record GuidanceReply(
    RequestType RequestType,
    IReadOnlyList<GuidanceOption> Options,
    ProposalVerdict? Verdict,
    string RecommendedNextStep,
    string Rationale,
    string? UnderstandingCheck,
    IReadOnlyList<UsageRecord> Usage);

public interface IGuidanceAdvisor
{
    Task<GuidanceReply> AdviseAsync(GuidanceRequest request, CancellationToken cancellationToken);
}
