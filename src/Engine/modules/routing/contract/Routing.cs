using TokyoWS.Engine.Modules.Connections.Contract;

namespace TokyoWS.Engine.Modules.Routing.Contract;

public sealed record RoutedDomain(string Key, string Name, IReadOnlyList<string> Repositories, IReadOnlyList<string> Checklist, string Reason, bool Related);

public sealed record ImpactRoute(IReadOnlyList<RoutedDomain> Domains, IReadOnlyList<string> Paths);

public interface IImpactRouter
{
    ImpactRoute Route(IReadOnlyList<DomainRule> domains, string repositoryKey, IReadOnlyList<string> paths);

    IReadOnlyList<string> PathsInDiff(string diff);

    IReadOnlyList<string> Citations(string text);
}
