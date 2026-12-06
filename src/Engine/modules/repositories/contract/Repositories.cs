using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Repositories.Contract;

public static class AssignmentOrigins
{
    public const string Operator = "operator";
    public const string Agent = "agent";
    public const string Default = "default";
    public const string Only = "only";
    public const string Remembered = "remembered";
}

public sealed record RepositoryResolution(string? RepositoryKey, string Origin, string Reason);

public sealed record RepositoryAssignment(string Source, string WorkKey, string RepositoryKey, string Origin, string Reason, DateTimeOffset UpdatedAt);

public interface IRepositoryResolver
{
    Task<RepositoryResolution> ResolveAsync(WorkItem item, string? requested, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepositoryAssignment>> ListAsync(DbSession session);

    Task<bool> ForgetAsync(DbSession session, string source, string workKey);
}
