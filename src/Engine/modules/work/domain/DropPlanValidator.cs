using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Modules.Work.Contract;

namespace TokyoWS.Engine.Modules.Work.Domain;

internal static class DropPlanValidator
{
    public static IReadOnlyList<DropPlanEntry> Normalize(IReadOnlyList<DropPlanEntry>? entries) =>
        (entries ?? [])
            .Select(entry => new DropPlanEntry(
                (entry.IssueKey ?? string.Empty).Trim(),
                string.IsNullOrWhiteSpace(entry.Assignee) ? null : entry.Assignee.Trim(),
                entry.Start,
                entry.End,
                (entry.DependsOn ?? []).Select(key => key.Trim()).Where(key => key.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim()))
            .ToList();

    public static IReadOnlyList<string> Validate(IReadOnlyList<DropPlanEntry> entries, Sprint sprint, IReadOnlyCollection<string> sprintIssues)
    {
        var problems = new List<string>();
        var keys = entries.Select(entry => entry.IssueKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var duplicate in entries.GroupBy(entry => entry.IssueKey, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"{duplicate.Key} is planned more than once.");
        }

        var sprintStart = sprint.Start is { } start ? DateOnly.FromDateTime(start.UtcDateTime) : (DateOnly?)null;
        var sprintEnd = sprint.End is { } end ? DateOnly.FromDateTime(end.UtcDateTime) : (DateOnly?)null;
        var byKey = entries.GroupBy(entry => entry.IssueKey, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (!sprintIssues.Contains(entry.IssueKey, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"{entry.IssueKey} is not in {sprint.Name}.");
            }

            if (entry.Start is { } from && entry.End is { } to && to < from)
            {
                problems.Add($"{entry.IssueKey} ends ({to:yyyy-MM-dd}) before it starts ({from:yyyy-MM-dd}).");
            }

            if (sprintStart is { } first && entry.Start < first || sprintEnd is { } last && entry.End > last)
            {
                problems.Add($"{entry.IssueKey} is planned outside the sprint ({sprintStart:yyyy-MM-dd} to {sprintEnd:yyyy-MM-dd}).");
            }

            foreach (var dependency in entry.DependsOn)
            {
                if (string.Equals(dependency, entry.IssueKey, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"{entry.IssueKey} cannot depend on itself.");
                }
                else if (!keys.Contains(dependency))
                {
                    problems.Add($"{entry.IssueKey} depends on {dependency}, which is not in the plan.");
                }
                else if (entry.Start is { } begins && byKey[dependency].End is { } finishes && begins <= finishes)
                {
                    problems.Add($"{entry.IssueKey} starts {begins:yyyy-MM-dd}, before {dependency} finishes ({finishes:yyyy-MM-dd}).");
                }
            }
        }

        if (Order(entries) is null)
        {
            problems.Add("The dependencies form a cycle; no ticket in it could start first.");
        }

        return problems;
    }

    public static IReadOnlyList<string>? Order(IReadOnlyList<DropPlanEntry> entries)
    {
        var known = entries.Select(entry => entry.IssueKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = entries
            .GroupBy(entry => entry.IssueKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().DependsOn.Where(known.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var start = entries.GroupBy(entry => entry.IssueKey, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First().Start ?? DateOnly.MaxValue, StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        while (pending.Count > 0)
        {
            var next = pending.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).OrderBy(key => start[key]).ThenBy(key => key, StringComparer.Ordinal).FirstOrDefault();
            if (next is null)
            {
                return null;
            }

            order.Add(next);
            pending.Remove(next);
            foreach (var dependencies in pending.Values)
            {
                dependencies.Remove(next);
            }
        }

        return order;
    }
}
