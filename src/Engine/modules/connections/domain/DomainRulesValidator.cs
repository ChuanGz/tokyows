using System.Text.RegularExpressions;
using TokyoWS.Engine.Modules.Connections.Contract;

namespace TokyoWS.Engine.Modules.Connections.Domain;

internal static partial class DomainRulesValidator
{
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);
    private const int MaxPatternLength = 300;
    private const int MaxChecklistItemLength = 500;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$")]
    private static partial Regex KeyPattern();

    public static IReadOnlyList<DomainRule> Normalize(IReadOnlyList<DomainRule>? domains) =>
        (domains ?? [])
            .Select(domain => new DomainRule(
                (domain.Key ?? string.Empty).Trim().ToLowerInvariant(),
                (domain.Name ?? string.Empty).Trim(),
                Clean(domain.Repositories),
                Clean(domain.Paths),
                Clean(domain.Checklist),
                Clean(domain.Relationships).Select(key => key.ToLowerInvariant()).Distinct().ToList()))
            .ToList();

    public static IReadOnlyList<string> Validate(IReadOnlyList<DomainRule> domains, IReadOnlyCollection<string> repositories)
    {
        var problems = new List<string>();
        var keys = domains.Select(domain => domain.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var duplicate in domains.GroupBy(domain => domain.Key).Where(group => group.Count() > 1))
        {
            problems.Add($"Domain '{duplicate.Key}' is listed more than once.");
        }

        foreach (var domain in domains)
        {
            var name = domain.Key.Length == 0 ? "A domain" : $"Domain '{domain.Key}'";
            if (!KeyPattern().IsMatch(domain.Key))
            {
                problems.Add($"{name}: the key must be lowercase letters, digits, and dashes.");
            }

            if (domain.Name.Length == 0)
            {
                problems.Add($"{name} needs a name.");
            }

            if (domain.Repositories.Count == 0)
            {
                problems.Add($"{name} names no repository.");
            }

            foreach (var repository in domain.Repositories.Where(repository => !repositories.Contains(repository, StringComparer.OrdinalIgnoreCase)))
            {
                problems.Add($"{name}: repository '{repository}' is not configured.");
            }

            foreach (var pattern in domain.Paths)
            {
                if (PatternProblem(pattern) is { } problem)
                {
                    problems.Add($"{name}: path pattern '{Short(pattern)}' {problem}");
                }
            }

            if (domain.Checklist.Count == 0)
            {
                problems.Add($"{name} needs at least one checklist item for Agents to follow.");
            }

            foreach (var item in domain.Checklist.Where(item => item.Length > MaxChecklistItemLength))
            {
                problems.Add($"{name}: checklist item '{Short(item)}' is longer than {MaxChecklistItemLength} characters.");
            }

            foreach (var related in domain.Relationships)
            {
                if (related == domain.Key)
                {
                    problems.Add($"{name} cannot be related to itself.");
                }
                else if (!keys.Contains(related))
                {
                    problems.Add($"{name}: related domain '{related}' does not exist.");
                }
            }
        }

        return problems;
    }

    internal static string? PatternProblem(string pattern)
    {
        if (pattern.Length > MaxPatternLength)
        {
            return $"is longer than {MaxPatternLength} characters.";
        }

        if (ParentSegment().IsMatch(pattern) || pattern.Contains(@"\.\./", StringComparison.Ordinal))
        {
            return "points outside the repository ('..' segments are not allowed).";
        }

        if (pattern.StartsWith('/') || pattern.StartsWith(@"^/", StringComparison.Ordinal) || AbsoluteDrive().IsMatch(pattern))
        {
            return "is absolute; use a path relative to the repository.";
        }

        try
        {
            _ = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
            return null;
        }
        catch (ArgumentException exception)
        {
            return $"is not a valid regular expression: {exception.Message}";
        }
    }

    [GeneratedRegex(@"(^|[/^\\])\.\.([/\\]|$)")]
    private static partial Regex ParentSegment();

    [GeneratedRegex(@"^\^?[A-Za-z]:")]
    private static partial Regex AbsoluteDrive();

    private static List<string> Clean(IReadOnlyList<string>? values) =>
        (values ?? []).Select(value => (value ?? string.Empty).Trim()).Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    private static string Short(string text) => text.Length > 60 ? text[..60] + "…" : text;
}
