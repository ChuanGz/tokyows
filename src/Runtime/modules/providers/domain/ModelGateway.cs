using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Domain;

internal sealed class ModelGateway(IEnumerable<IModelProvider> providers) : IModelGateway
{
    private readonly Dictionary<string, IModelProvider> byName =
        providers.ToDictionary(provider => provider.Name, StringComparer.OrdinalIgnoreCase);

    public Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken)
    {
        if (!byName.TryGetValue(modelCall.Provider, out var provider))
        {
            return Task.FromResult(new ModelResponse(
                false,
                null,
                $"Provider '{modelCall.Provider}' is not supported.",
                new UsageRecord(modelCall.CallRef, modelCall.Provider, modelCall.Model, modelCall.Effort, null, null, null, null, 0, null, UsageProvenance.Unavailable)));
        }

        return provider.InvokeAsync(modelCall, cancellationToken);
    }

    public Task<string?> CheckAsync(string provider, CancellationToken cancellationToken) =>
        byName.TryGetValue(provider, out var adapter)
            ? adapter.CheckAsync(cancellationToken)
            : Task.FromResult<string?>($"Provider '{provider}' is not supported.");
}
