using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Mapping;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.GitHub.Client;

internal sealed class GitHubClient(GitHubOptions options, IGitHubTokenSource tokens, HttpClient http)
{
    public const string Connector = "github";
    public const int PageSize = 100;

    public GitHubOptions Options { get; } = options;

    public IGitHubTokenSource Tokens { get; } = tokens;

    public string Repository => $"repos/{Uri.EscapeDataString(Options.Owner.Trim())}/{Uri.EscapeDataString(Options.Repository.Trim())}";

    public string Name => $"{Options.Owner.Trim()}/{Options.Repository.Trim()}";

    public ConnectorError? ConfigurationError()
    {
        if (!Options.Enabled)
        {
            return new ConnectorError(Connector, ConnectorErrorKind.Invalid, "The GitHub connection is disabled in configuration.");
        }

        if (string.IsNullOrWhiteSpace(Options.Owner) || string.IsNullOrWhiteSpace(Options.Repository))
        {
            return new ConnectorError(Connector, ConnectorErrorKind.Invalid, "GitHub needs both Owner and Repository in configuration.");
        }

        return Uri.TryCreate(Options.ApiBaseUrl, UriKind.Absolute, out _)
            ? null
            : new ConnectorError(Connector, ConnectorErrorKind.Invalid, "No valid GitHub API base URL is configured.");
    }

    public ConnectorError? CheckReady() =>
        ConfigurationError() ?? (Tokens.Resolve().IsPresent ? null : new ConnectorError(Connector, ConnectorErrorKind.Unauthorized, MissingTokenMessage()));

    public string MissingTokenMessage() => string.IsNullOrWhiteSpace(Options.TokenEnv)
        ? "No GitHub token: run 'gh auth login' or configure TokenEnv."
        : $"No GitHub token: the environment variable '{Options.TokenEnv}' is empty{(Options.UseGhCli ? " and 'gh auth token' gave none" : string.Empty)}.";

    public Task<ConnectorResult<JsonElement>> GetAsync(string relativeUrl, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, relativeUrl, null, cancellationToken);

    public Task<ConnectorResult<JsonElement>> PostAsync(string relativeUrl, object body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, relativeUrl, body, cancellationToken);

    public async Task<ConnectorResult<IReadOnlyList<JsonElement>>> GetAllAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        var separator = relativeUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var items = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var response = await GetAsync($"{relativeUrl}{separator}per_page={PageSize}&page={page}", cancellationToken);
            if (!response.IsSuccess)
            {
                return ConnectorResult.Fail<IReadOnlyList<JsonElement>>(response.Error!);
            }

            var batch = response.Value.ValueKind == JsonValueKind.Array ? response.Value.EnumerateArray().ToList() : [];
            items.AddRange(batch);
            if (batch.Count < PageSize)
            {
                return ConnectorResult.Ok<IReadOnlyList<JsonElement>>(items);
            }
        }
    }

    public async Task<ConnectorResult<IReadOnlyList<JsonElement>>> ListIssuesAsync(CancellationToken cancellationToken)
    {
        var all = await GetAllAsync($"{Repository}/issues?state=all", cancellationToken);
        return all.IsSuccess
            ? ConnectorResult.Ok<IReadOnlyList<JsonElement>>(all.Value!.Where(issue => !GitHubMapping.IsPullRequest(issue)).ToList())
            : all;
    }

    private async Task<ConnectorResult<JsonElement>> SendAsync(HttpMethod method, string relativeUrl, object? body, CancellationToken cancellationToken)
    {
        var notReady = CheckReady();
        if (notReady is not null)
        {
            return ConnectorResult.Fail<JsonElement>(notReady);
        }

        var isWrite = method != HttpMethod.Get;
        using var request = CreateRequest(method, relativeUrl, body);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return response.IsSuccessStatusCode
                ? Parse(text)
                : Fail(PlatformClient.Classify(response.StatusCode, isWrite), $"HTTP {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] + "…" : text)}");
        }
        catch (HttpRequestException exception)
        {
            return Fail(isWrite ? ConnectorErrorKind.UnknownResult : ConnectorErrorKind.Unavailable, exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(isWrite ? ConnectorErrorKind.UnknownResult : ConnectorErrorKind.Unavailable, "The GitHub request timed out.");
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativeUrl, object? body)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(Options.ApiBaseUrl.TrimEnd('/') + "/"), relativeUrl.TrimStart('/')));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Tokens.Resolve().Value);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("TokyoWS", null));
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static ConnectorResult<JsonElement> Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            return ConnectorResult.Ok<JsonElement>(document.RootElement.Clone());
        }
        catch (JsonException)
        {
            return Fail(ConnectorErrorKind.Invalid, "GitHub returned a response that is not JSON.");
        }
    }

    private static ConnectorResult<JsonElement> Fail(ConnectorErrorKind kind, string message) => ConnectorResult.Fail<JsonElement>(Connector, kind, message);
}
