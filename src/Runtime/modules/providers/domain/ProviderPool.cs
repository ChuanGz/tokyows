using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Domain;

internal sealed class ProviderPool(IEnumerable<IModelProvider> providers, IModelGateway gateway, IQuotaReader quota) : IProviderPool
{
    public IReadOnlyList<string> Providers { get; } = providers.Select(provider => provider.Name).ToList();

    public async Task<ProviderStatus> CheckAsync(string provider, CancellationToken cancellationToken)
    {
        var reason = await gateway.CheckAsync(provider, cancellationToken);
        return new ProviderStatus(provider, reason is null, reason);
    }

    public Task<QuotaReading> ReadQuotaAsync(string provider, bool refresh, CancellationToken cancellationToken) =>
        quota.ReadAsync(provider, refresh, cancellationToken);
}
