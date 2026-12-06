namespace TokyoWS.Connectors.Contract;

public sealed record WorkspaceLease(string RunId, string RepositoryKey, string Path, string BaseRevision);

public interface IWorkspace
{
    Task<ConnectorResult<WorkspaceLease>> PrepareAsync(string runId, string repositoryKey, string? workKey, CancellationToken cancellationToken);

    Task<ConnectorResult<string>> GetChangesAsync(WorkspaceLease lease, CancellationToken cancellationToken);

    Task<ConnectorResult<string>> SnapshotAsync(WorkspaceLease lease, string name, CancellationToken cancellationToken);

    Task<ConnectorResult<string>> GetChangesSinceAsync(WorkspaceLease lease, string revision, CancellationToken cancellationToken);

    Task<ConnectorResult<string?>> CommitAsync(WorkspaceLease lease, string message, CancellationToken cancellationToken);
}

public enum WorkspaceOpenTarget
{
    VsCode,
    Explorer,
}

public sealed record WorkspaceOpenResult(bool Allowed, bool Launched, string? ResolvedPath, string? Error);

public interface IWorkspaceOpener
{
    WorkspaceOpenResult Validate(string path);

    WorkspaceOpenResult Open(string path, WorkspaceOpenTarget target);
}
