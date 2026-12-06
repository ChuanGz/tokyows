namespace TokyoWS.Runtime.Contract;

public sealed record RepositoryCandidate(string Key, string Path);

public sealed record RepositoryChoiceRequest(
    string WorkKey,
    string WorkItem,
    IReadOnlyList<RepositoryCandidate> Candidates,
    AgentProfileSnapshot? Agent = null);

public sealed record RepositoryChoiceReply(string? RepositoryKey, string Reason, string? Error, IReadOnlyList<UsageRecord> Usage);

public interface IRepositoryAdvisor
{
    Task<RepositoryChoiceReply> ChooseAsync(RepositoryChoiceRequest request, CancellationToken cancellationToken);
}
