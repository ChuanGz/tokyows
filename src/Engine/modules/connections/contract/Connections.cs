using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Connections.Contract;

public sealed record DomainRule(
    string Key,
    string Name,
    IReadOnlyList<string> Repositories,
    IReadOnlyList<string> Paths,
    IReadOnlyList<string> Checklist,
    IReadOnlyList<string> Relationships);

public sealed record DomainProfile(long Version, DateTimeOffset CreatedAt, string Actor, string? Notes, IReadOnlyList<DomainRule> Domains);

public sealed record DomainProfileSummary(long Version, DateTimeOffset CreatedAt, string Actor, string? Notes, int Domains);

public sealed record ConnectionsView(IReadOnlyList<ConnectionInfo> Connections, DomainProfile Rules, IReadOnlyList<DomainProfileSummary> History);

public sealed record SaveDomainRulesCommand(string RequestId, long ExpectedVersion, string? Notes, IReadOnlyList<DomainRule> Domains);

public interface IConnections
{
    Task<DomainProfile> CurrentAsync(DbSession session);

    Task<ConnectionsView> ViewAsync(DbSession session);

    Task<VersionResult<DomainProfile>> SaveAsync(SaveDomainRulesCommand command, CancellationToken cancellationToken);

    Task<ProbeResult> ProbeAsync(string name, CancellationToken cancellationToken);
}
