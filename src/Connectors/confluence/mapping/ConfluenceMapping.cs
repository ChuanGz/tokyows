using System.Text.Json;
using System.Text.RegularExpressions;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Confluence.Mapping;

internal static partial class ConfluenceMapping
{
    [GeneratedRegex("@@@(end)?hl@@@")]
    private static partial Regex HighlightMarkers();

    [GeneratedRegex("^[A-Za-z0-9_~-]+$")]
    private static partial Regex SpaceKey();

    public static string BuildCql(string query, IReadOnlyList<string> spaces)
    {
        var escaped = query.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        var cql = $"type = page AND text ~ \"{escaped}\"";
        var validSpaces = spaces.Where(space => SpaceKey().IsMatch(space)).ToList();
        if (validSpaces.Count > 0)
        {
            cql += $" AND space in ({string.Join(", ", validSpaces.Select(space => $"\"{space}\""))})";
        }

        return cql;
    }

    public static KnowledgeHit ToHit(JsonElement result, string baseUrl)
    {
        var title = Json.Text(result, "title");
        if (title.Length == 0)
        {
            title = Json.Text(result, "content", "title");
        }

        var relative = Json.Text(result, "url");
        var url = relative.Length == 0 ? null : relative.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? relative : $"{baseUrl.TrimEnd('/')}{relative}";
        var excerpt = HighlightMarkers().Replace(Json.Text(result, "excerpt"), string.Empty).Trim();
        return new KnowledgeHit("confluence", title, excerpt, url, Json.Date(result, "lastModified"));
    }
}
