using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Contract;

public sealed record ModelCall(
    string CallRef,
    string Provider,
    string Model,
    string Effort,
    string Prompt,
    string OutputSchemaJson,
    string WorkingDirectory,
    AccessMode Access,
    IReadOnlyList<string> AllowedCommands,
    TimeSpan Timeout,
    string ScriptKey,
    IReadOnlyList<string>? AdditionalDirectories = null);

public sealed record ModelResponse(bool Succeeded, string? StructuredJson, string? Error, UsageRecord Usage)
{
    public IReadOnlyList<PermissionNeed> Denials { get; init; } = [];
}

public interface IModelGateway
{
    Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken);

    Task<string?> CheckAsync(string provider, CancellationToken cancellationToken);
}

public interface IModelProvider
{
    string Name { get; }

    Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken);

    Task<string?> CheckAsync(CancellationToken cancellationToken);
}
