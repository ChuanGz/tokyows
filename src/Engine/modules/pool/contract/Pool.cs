using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Pool.Contract;

public sealed record PoolProvider(string Name, bool Enabled, IReadOnlyList<string> Models, IReadOnlyList<string> Efforts);

public sealed record TierCandidate(string Provider, string Model, string Effort, string? QuotaScope = null)
{
    public string Scope => string.IsNullOrWhiteSpace(QuotaScope) ? Provider : QuotaScope.Trim();
}

public sealed record PoolTier(string Key, IReadOnlyList<TierCandidate> Candidates);

public static class Tiers
{
    public static readonly IReadOnlyList<string> All = ["T1", "T2", "T3", "T4"];

    public static int Rank(string? tier) => tier is null ? -1 : All.ToList().FindIndex(key => string.Equals(key, tier.Trim(), StringComparison.OrdinalIgnoreCase));

    public static (string Default, string Min, string Max) DefaultFor(string roleKey) => roleKey switch
    {
        RoleKeys.Analyst => ("T2", "T2", "T4"),
        RoleKeys.Architect => ("T3", "T2", "T4"),
        RoleKeys.BackendEngineer or RoleKeys.FrontendEngineer => ("T2", "T1", "T4"),
        RoleKeys.Verifier => ("T1", "T1", "T3"),
        RoleKeys.Reviewer => ("T3", "T2", "T4"),
        RoleKeys.TeamLead => ("T3", "T2", "T4"),
        _ => ("T2", "T1", "T4"),
    };
}

public sealed record PoolCatalog(IReadOnlyList<PoolProvider> Providers, IReadOnlyList<PoolTier>? Tiers = null)
{
    public PoolTier? Tier(string key) =>
        (Tiers ?? []).FirstOrDefault(tier => string.Equals(tier.Key, key, StringComparison.OrdinalIgnoreCase));

    public PoolProvider? Find(string provider) =>
        Providers.FirstOrDefault(candidate => string.Equals(candidate.Name, provider, StringComparison.OrdinalIgnoreCase));

    public string? Check(string provider, string model, string effort)
    {
        var entry = Find(provider);
        if (entry is null)
        {
            return $"Provider '{provider}' is not in the pool.";
        }

        if (!entry.Enabled)
        {
            return $"Provider '{provider}' is disabled in the pool.";
        }

        if (!entry.Models.Contains(model, StringComparer.OrdinalIgnoreCase))
        {
            return $"Model '{model}' is not in the pool for '{provider}'. Allowed: {string.Join(", ", entry.Models)}.";
        }

        return entry.Efforts.Contains(effort, StringComparer.OrdinalIgnoreCase)
            ? null
            : $"Effort '{effort}' is not allowed for '{provider}'. Allowed: {string.Join(", ", entry.Efforts)}.";
    }
}

public sealed record PoolVersion(long Version, DateTimeOffset CreatedAt, string Actor, PoolCatalog Catalog);

public sealed record QuotaSnapshot(string Provider, DateTimeOffset CapturedAt, QuotaWindow? FiveHour, QuotaWindow? Weekly, UsageProvenance Provenance, string? Detail);

public sealed record PoolView(PoolVersion Current, IReadOnlyList<ProviderStatus> Status, IReadOnlyList<QuotaSnapshot> Quotas);

public sealed record SavePoolCommand(string RequestId, long ExpectedVersion, PoolCatalog Catalog);

public sealed record ProbeQuotaCommand(string? Provider);

public interface IPool
{
    Task<PoolVersion> CurrentAsync(DbSession session);

    Task<PoolView> ViewAsync(DbSession session, CancellationToken cancellationToken);

    Task<VersionResult<PoolVersion>> SaveAsync(SavePoolCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<QuotaSnapshot>> ProbeQuotaAsync(ProbeQuotaCommand command, CancellationToken cancellationToken);
}
