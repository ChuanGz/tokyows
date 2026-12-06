using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.GitHub.Mapping;

internal sealed record GitHubIdentity(string Key, string Title, int Number, string? Url, bool Keyed);

internal static partial class GitHubMapping
{
    public const string Source = "github";
    public const string NumberPrefix = "GH-";
    public const string StatusPrefix = "status:";
    public const string TypePrefix = "type:";

    [GeneratedRegex(@"^(?<key>[A-Z][A-Z0-9]+-\d+)(?![\w-])[ \t]*(?:[:—–-][ \t]*)?(?<title>.*)$", RegexOptions.Singleline)]
    private static partial Regex KeyPrefix();

    [GeneratedRegex(@"^[A-Z][A-Z0-9]+-\d+$")]
    private static partial Regex IssueKey();

    [GeneratedRegex(@"^[ \t]*\*{0,2}Blocked by:?\*{0,2}[ \t]*(?<refs>[^\r\n]*)$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BlockedByLine();

    [GeneratedRegex(@"#(?<number>\d+)(?:[ \t]*\((?<key>[A-Z][A-Z0-9]+-\d+)\))?|(?<key>\b[A-Z][A-Z0-9]+-\d+\b)")]
    private static partial Regex Reference();

    public static bool IsKey(string key) => IssueKey().IsMatch(key);

    public static (string? Key, string Title) SplitTitle(string title)
    {
        var match = KeyPrefix().Match(title.Trim());
        return match.Success ? (match.Groups["key"].Value, match.Groups["title"].Value.Trim()) : (null, title.Trim());
    }

    public static bool TryParseNumber(string key, out int number)
    {
        var text = key.Trim();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }
        else if (text.StartsWith(NumberPrefix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[NumberPrefix.Length..];
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
    }

    public static bool IsPullRequest(JsonElement issue) => issue.ValueKind == JsonValueKind.Object && issue.TryGetProperty("pull_request", out _);

    public static int Number(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty("number", out var number) && number.TryGetInt32(out var value) ? value : 0;

    public static GitHubIdentity Identify(JsonElement issue)
    {
        var number = Number(issue);
        var (key, title) = SplitTitle(Json.Text(issue, "title"));
        var url = Json.Text(issue, "html_url");
        return new GitHubIdentity(key ?? $"{NumberPrefix}{number}", title, number, url.Length == 0 ? null : url, key is not null);
    }

    public static bool HasPermission(JsonElement repository, string role) =>
        repository.ValueKind == JsonValueKind.Object
        && repository.TryGetProperty("permissions", out var permissions)
        && permissions.ValueKind == JsonValueKind.Object
        && permissions.TryGetProperty(role, out var granted)
        && granted.ValueKind == JsonValueKind.True;

    public static IReadOnlyList<string> Labels(JsonElement issue) =>
        Json.Array(issue, "labels")
            .Select(label => label.ValueKind == JsonValueKind.String ? label.GetString() ?? string.Empty : Json.Text(label, "name"))
            .Where(name => name.Length > 0)
            .ToList();

    public static string LabelName(string prefix, string value) => prefix + value.Trim().ToLowerInvariant().Replace(' ', '-');

    public static IReadOnlyDictionary<int, string> KeysByNumber(IEnumerable<JsonElement> issues) =>
        issues.Select(Identify).GroupBy(identity => identity.Number).ToDictionary(group => group.Key, group => group.First().Key);

    public static WorkItem ToWorkItem(JsonElement issue, IEnumerable<JsonElement> comments)
    {
        var identity = Identify(issue);
        var labels = Labels(issue);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Status"] = Status(issue, labels),
            ["Type"] = LabelValue(labels, TypePrefix) ?? string.Empty,
            ["Assignee"] = Assignee(issue),
            ["Number"] = identity.Number.ToString(CultureInfo.InvariantCulture),
            ["Labels"] = string.Join(", ", labels),
        };

        return new WorkItem(
            new WorkReference(Source, identity.Key),
            identity.Title,
            Json.Text(issue, "body"),
            identity.Url,
            fields.Where(field => field.Value.Length > 0).ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal),
            comments.Select(comment => new WorkItemComment(Json.Text(comment, "user", "login"), Json.Date(comment, "created_at"), Json.Text(comment, "body"))).ToList());
    }

    public static SprintIssue ToSprintIssue(JsonElement issue, IReadOnlyDictionary<int, string> keysByNumber)
    {
        var identity = Identify(issue);
        var labels = Labels(issue);
        var assignee = Assignee(issue);
        return new SprintIssue(
            new WorkReference(Source, identity.Key),
            identity.Title,
            Status(issue, labels),
            assignee.Length == 0 ? null : assignee,
            LabelValue(labels, TypePrefix),
            BlockedBy(Json.Text(issue, "body"), identity.Key, keysByNumber));
    }

    public static IReadOnlyList<string> BlockedBy(string body, string key, IReadOnlyDictionary<int, string> keysByNumber) =>
        BlockedByLine().Matches(body)
            .SelectMany(line => Reference().Matches(line.Groups["refs"].Value))
            .Select(reference => reference.Groups["key"].Success ? reference.Groups["key"].Value : KeyOfNumber(reference.Groups["number"].Value, keysByNumber))
            .Where(candidate => candidate != key)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    public static string ReplaceBlockedBy(string markdown, string replacement) =>
        BlockedByLine().Replace(markdown, _ => replacement, 1);

    private static string KeyOfNumber(string text, IReadOnlyDictionary<int, string> keysByNumber) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && keysByNumber.TryGetValue(number, out var key) ? key : $"{NumberPrefix}{text}";

    private static string Status(JsonElement issue, IReadOnlyList<string> labels) =>
        LabelValue(labels, StatusPrefix) ?? (Json.Text(issue, "state") == "closed" ? "Closed" : "Open");

    private static string? LabelValue(IReadOnlyList<string> labels, string prefix) =>
        labels.Where(label => label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && label.Length > prefix.Length).Select(label => label[prefix.Length..].Trim()).FirstOrDefault();

    private static string Assignee(JsonElement issue) =>
        string.Join(" / ", Json.Array(issue, "assignees").Select(user => Json.Text(user, "login")).Where(login => login.Length > 0));
}
