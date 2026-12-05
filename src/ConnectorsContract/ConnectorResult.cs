namespace TokyoWS.Connectors.Contract;

public enum ConnectorErrorKind
{
    Unauthorized,
    NotFound,
    RateLimited,
    Unavailable,
    UnknownResult,
    NotPermitted,
    Invalid,
}

public sealed record ConnectorError(string Connector, ConnectorErrorKind Kind, string Message)
{
    public override string ToString() => $"{Connector}: {Kind} — {Message}";
}

public sealed class ConnectorResult<T>
{
    internal ConnectorResult(T? value, ConnectorError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public ConnectorError? Error { get; }

    public bool IsSuccess => Error is null;
}

public static class ConnectorResult
{
    public static ConnectorResult<T> Ok<T>(T value) => new(value, null);

    public static ConnectorResult<T> Fail<T>(ConnectorError error) => new(default, error);

    public static ConnectorResult<T> Fail<T>(string connector, ConnectorErrorKind kind, string message) =>
        new(default, new ConnectorError(connector, kind, message));
}
