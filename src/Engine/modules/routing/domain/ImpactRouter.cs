using System.Text.RegularExpressions;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Routing.Contract;

namespace TokyoWS.Engine.Modules.Routing.Domain;

internal sealed partial class ImpactRouter : IImpactRouter
{
    private const int MaxPaths = 400;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);

    [GeneratedRegex(@"^diff --git a/(?<a>\S+) b/(?<b>\S+)", RegexOptions.Multiline)]
    private static partial Regex DiffHeader();

    [GeneratedRegex(@"(?<![\w/\\.:-])(?<path>(?:[\w.-]+[/\\])+[\w.-]+\.[A-Za-z0-9]{1,8})(?::\d+)?")]
    private static partial Regex CitedPath();

    public ImpactRoute Route(IReadOnlyList<DomainRule> domains, string repositoryKey, IReadOnlyList<string> paths)
    {
        var normalized = paths.Select(Normalize).Where(path => path.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPaths).ToList();
        var matched = new Dictionary<string, RoutedDomain>(StringComparer.Ordinal);

        foreach (var domain in domains.Where(domain => domain.Repositories.Contains(repositoryKey, StringComparer.OrdinalIgnoreCase)))
        {
            if (domain.Paths.Count == 0)
            {
                matched[domain.Key] = Routed(domain, $"covers the whole repository '{repositoryKey}'", related: false);
                continue;
            }

            var hit = normalized.FirstOrDefault(path => domain.Paths.Any(pattern => Matches(pattern, path)));
            if (hit is not null)
            {
                var more = normalized.Count(path => domain.Paths.Any(pattern => Matches(pattern, path))) - 1;
                matched[domain.Key] = Routed(domain, more > 0 ? $"touches {hit} and {more} more" : $"touches {hit}", related: false);
            }
        }

        var byKey = domains.ToDictionary(domain => domain.Key, StringComparer.Ordinal);
        foreach (var source in matched.Values.Where(domain => !domain.Related).ToList())
        {
            foreach (var related in byKey[source.Key].Relationships)
            {
                if (!matched.ContainsKey(related) && byKey.TryGetValue(related, out var domain))
                {
                    matched[related] = Routed(domain, $"related to {source.Name}", related: true);
                }
            }
        }

        return new ImpactRoute(matched.Values.OrderBy(domain => domain.Related).ThenBy(domain => domain.Key, StringComparer.Ordinal).ToList(), normalized);
    }

    public IReadOnlyList<string> PathsInDiff(string diff) =>
        DiffHeader().Matches(diff).SelectMany(match => new[] { match.Groups["a"].Value, match.Groups["b"].Value }).Distinct(StringComparer.Ordinal).ToList();

    public IReadOnlyList<string> Citations(string text) =>
        CitedPath().Matches(text).Select(match => match.Groups["path"].Value.Replace('\\', '/')).Where(path => !path.Contains("://", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

    private static bool Matches(string pattern, string path)
    {
        try
        {
            return Regex.IsMatch(path, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string Normalize(string path)
    {
        var normalized = path.Replace('\\', '/').Trim();
        while (normalized.StartsWith("./", StringComparison.Ordinal) || normalized.StartsWith('/'))
        {
            normalized = normalized[(normalized.StartsWith('/') ? 1 : 2)..];
        }

        return normalized;
    }

    private static RoutedDomain Routed(DomainRule domain, string reason, bool related) =>
        new(domain.Key, domain.Name, domain.Repositories, domain.Checklist, reason, related);
}
