using System.Text.Json;
using System.Text.Json.Serialization;

namespace TokyoWS.Engine.Kernel;

public static class Ids
{
    public static string New(string prefix) => $"{prefix}_{Guid.CreateVersion7():N}";
}

public static class Labels
{
    public const string WorkflowEngine = "Workflow Engine";
}

public static class Prose
{
    public static string Sentence(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' or '…' ? trimmed : trimmed + ".";
    }
}

public interface IEngineEvent
{
    string RunId { get; }

    string Type { get; }
}

public static class EngineJson
{
    public static readonly JsonSerializerOptions Options = Create();

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json) => string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, Options);

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}

public enum ControlErrorKind
{
    NotFound,
    Conflict,
    Invalid,
    NotAllowed,
    Unavailable,
}

public sealed record ControlResult(bool Succeeded, string? RunId, long? Revision, string Message, ControlErrorKind? Error)
{
    public static ControlResult Ok(string runId, long revision, string message) => new(true, runId, revision, message, null);

    public static ControlResult Fail(ControlErrorKind kind, string message, string? runId = null) => new(false, runId, null, message, kind);
}

public sealed record VersionResult<T>(bool Succeeded, T? Value, string Message, ControlErrorKind? Error, IReadOnlyList<string> Problems)
    where T : class;

public static class VersionResult
{
    public static VersionResult<T> Ok<T>(T value, string message)
        where T : class => new(true, value, message, null, []);

    public static VersionResult<T> Fail<T>(ControlErrorKind kind, string message, IReadOnlyList<string>? problems = null)
        where T : class => new(false, null, message, kind, problems ?? []);
}
