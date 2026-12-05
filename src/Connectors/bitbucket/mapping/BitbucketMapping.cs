using System.Text.Json;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Bitbucket.Mapping;

internal static class BitbucketMapping
{
    public static RepositoryInfo ToRepository(JsonElement repository, JsonElement? defaultBranch)
    {
        var cloneUrl = Json.Array(repository, "links", "clone")
            .Where(link => Json.Text(link, "name") == "http")
            .Select(link => Json.Text(link, "href"))
            .FirstOrDefault();
        var webUrl = Json.Array(repository, "links", "self").Select(link => Json.Text(link, "href")).FirstOrDefault();
        return new RepositoryInfo(
            Json.Text(repository, "project", "key"),
            Json.Text(repository, "slug"),
            Json.Text(repository, "name"),
            defaultBranch is null ? null : NullIfEmpty(Json.Text(defaultBranch.Value, "displayId")),
            NullIfEmpty(cloneUrl),
            NullIfEmpty(webUrl));
    }

    public static PullRequestInfo ToPullRequest(JsonElement pullRequest) => new(
        long.TryParse(Json.Text(pullRequest, "id"), System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0,
        Json.Text(pullRequest, "title"),
        Json.Text(pullRequest, "state"),
        Json.Text(pullRequest, "author", "user", "displayName"),
        Json.Text(pullRequest, "fromRef", "displayId"),
        Json.Text(pullRequest, "toRef", "displayId"),
        NullIfEmpty(Json.Array(pullRequest, "links", "self").Select(link => Json.Text(link, "href")).FirstOrDefault()));

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
