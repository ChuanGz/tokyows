namespace TokyoWS.Connectors.Contract;

public enum ConnectionKind
{
    Repository,
    Platform,
}

public enum ProbeStatus
{
    Ok,
    Disabled,
    Misconfigured,
    Unreachable,
}

public sealed record ConnectionInfo(
    string Name,
    ConnectionKind Kind,
    bool Enabled,
    string Location,
    IReadOnlyList<string> Members,
    string? TokenEnv,
    bool TokenPresent,
    IReadOnlyList<string> PermittedOperations);

public sealed record ProbeResult(string Name, ProbeStatus Status, string Detail, DateTimeOffset CheckedAt);

public interface IConnectionProbe
{
    IReadOnlyList<ConnectionInfo> Describe();

    Task<ProbeResult> ProbeAsync(string name, CancellationToken cancellationToken);

    bool ContainsSecret(string text);

    string Redact(string text);
}
