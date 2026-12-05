namespace TokyoWS.Runtime.Contract;

public sealed record EvaluationRequest(
    string ProposalId,
    string Target,
    string Evidence,
    string Before,
    string After,
    IReadOnlyList<string> Rubric,
    AgentProfileSnapshot? Judge = null,
    IReadOnlyList<SkillSnapshot>? Skills = null);

public static class EvaluationVerdicts
{
    public const string Better = "better";
    public const string Same = "same";
    public const string Worse = "worse";

    public static readonly IReadOnlyList<string> All = [Better, Same, Worse];
}

public sealed record EvaluationResult(string Verdict, IReadOnlyList<int> BeforeScores, IReadOnlyList<int> AfterScores, string Rationale, IReadOnlyList<string> Risks);

public sealed record EvaluationReply(EvaluationResult? Result, string? Error, IReadOnlyList<UsageRecord> Usage);

public interface IProposalJudge
{
    Task<EvaluationReply> CompareAsync(EvaluationRequest request, CancellationToken cancellationToken);
}
