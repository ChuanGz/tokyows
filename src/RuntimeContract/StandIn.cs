namespace TokyoWS.Runtime.Contract;

public sealed record StandInRequest(
    string Id,
    string Kind,
    string WorkItem,
    string Question,
    string Context,
    IReadOnlyList<string> Options,
    string? Recommendation,
    string Provider,
    string Model,
    string Effort,
    string KnowledgeDirectory);

public sealed record StandInAnswer(
    string Direction,
    string? Choice,
    string Rationale,
    IReadOnlyList<string> Sources,
    string Confidence,
    bool NeedsOperator,
    string? OperatorQuestion);

public sealed record StandInReply(StandInAnswer? Answer, string? Error, IReadOnlyList<UsageRecord> Usage);

public interface IOperatorStandIn
{
    Task<StandInReply> AnswerAsync(StandInRequest request, CancellationToken cancellationToken);
}
