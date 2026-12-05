using System.Text.Json;
using System.Text.RegularExpressions;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Jira.Mapping;

internal static partial class JiraMapping
{
    [GeneratedRegex("^[A-Z][A-Z0-9_]+-[0-9]+$")]
    private static partial Regex IssueKey();

    public static bool IsIssueKey(string key) => IssueKey().IsMatch(key);

    public static string EscapeJql(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    public static WorkItem ToWorkItem(JsonElement issue, string baseUrl)
    {
        var key = Json.Text(issue, "key");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["status"] = Json.Text(issue, "fields", "status", "name"),
            ["type"] = Json.Text(issue, "fields", "issuetype", "name"),
            ["priority"] = Json.Text(issue, "fields", "priority", "name"),
            ["assignee"] = Json.Text(issue, "fields", "assignee", "displayName"),
            ["reporter"] = Json.Text(issue, "fields", "reporter", "displayName"),
            ["labels"] = string.Join(", ", Json.Array(issue, "fields", "labels").Select(label => label.GetString())),
        };

        var comments = Json.Array(issue, "fields", "comment", "comments")
            .Select(comment => new WorkItemComment(
                Json.Text(comment, "author", "displayName"),
                Json.Date(comment, "created"),
                Json.Text(comment, "body")))
            .ToList();

        return new WorkItem(
            new WorkReference("jira", key),
            Json.Text(issue, "fields", "summary"),
            Json.Text(issue, "fields", "description"),
            $"{baseUrl.TrimEnd('/')}/browse/{key}",
            fields.Where(field => field.Value.Length > 0).ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal),
            comments);
    }

    public static KnowledgeHit ToHit(JsonElement issue, string baseUrl)
    {
        var key = Json.Text(issue, "key");
        var description = Json.Text(issue, "fields", "description");
        return new KnowledgeHit(
            "jira",
            $"{key}: {Json.Text(issue, "fields", "summary")}",
            description.Length > 300 ? description[..300] + "…" : description,
            $"{baseUrl.TrimEnd('/')}/browse/{key}",
            Json.Date(issue, "fields", "updated"));
    }
}
