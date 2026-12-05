using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;

namespace TokyoWS.Connectors.Kernel;

internal sealed class PlatformClient(string connector, PlatformOptions options, HttpClient http)
{
    public string Connector { get; } = connector;

    public PlatformOptions Options { get; } = options;

    public ConnectorError? CheckReady(string operation)
    {
        if (!Options.Enabled)
        {
            return new ConnectorError(Connector, ConnectorErrorKind.Invalid, "The connection is disabled in configuration.");
        }

        if (!Options.PermittedOperations.Contains(operation, StringComparer.OrdinalIgnoreCase))
        {
            return new ConnectorError(Connector, ConnectorErrorKind.NotPermitted, $"Operation '{operation}' is not permitted for this connection.");
        }

        if (string.IsNullOrWhiteSpace(Options.BaseUrl))
        {
            return new ConnectorError(Connector, ConnectorErrorKind.Invalid, "No base URL is configured.");
        }

        if (string.IsNullOrWhiteSpace(Token()))
        {
            return new ConnectorError(Connector, ConnectorErrorKind.Unauthorized, $"The environment variable '{Options.TokenEnv}' holds no token.");
        }

        return null;
    }

    public Task<ConnectorResult<JsonElement>> GetAsync(string operation, string relativeUrl, CancellationToken cancellationToken) =>
        SendAsync(operation, HttpMethod.Get, relativeUrl, null, isWrite: false, cancellationToken);

    public Task<ConnectorResult<JsonElement>> PostAsync(string operation, string relativeUrl, object body, CancellationToken cancellationToken) =>
        SendAsync(operation, HttpMethod.Post, relativeUrl, body, isWrite: true, cancellationToken);

    private async Task<ConnectorResult<JsonElement>> SendAsync(string operation, HttpMethod method, string relativeUrl, object? body, bool isWrite, CancellationToken cancellationToken)
    {
        var notReady = CheckReady(operation);
        if (notReady is not null)
        {
            return ConnectorResult.Fail<JsonElement>(notReady);
        }

        using var request = new HttpRequestMessage(method, new Uri(new Uri(Options.BaseUrl.TrimEnd('/') + "/"), relativeUrl.TrimStart('/')));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
        {
            request.Content = JsonContent(body);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            return Fail(isWrite ? ConnectorErrorKind.UnknownResult : ConnectorErrorKind.Unavailable, exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(isWrite ? ConnectorErrorKind.UnknownResult : ConnectorErrorKind.Unavailable, "The request timed out.");
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Fail(Classify(response.StatusCode, isWrite), $"HTTP {(int)response.StatusCode}: {Shorten(text)}");
            }

            try
            {
                using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
                return ConnectorResult.Ok<JsonElement>(document.RootElement.Clone());
            }
            catch (JsonException)
            {
                return Fail(ConnectorErrorKind.Invalid, "The platform returned a response that is not JSON.");
            }
        }
    }

    internal static ConnectorErrorKind Classify(HttpStatusCode status, bool isWrite) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ConnectorErrorKind.Unauthorized,
        HttpStatusCode.NotFound => ConnectorErrorKind.NotFound,
        HttpStatusCode.TooManyRequests => ConnectorErrorKind.RateLimited,
        HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => ConnectorErrorKind.Invalid,
        _ when (int)status >= 500 => isWrite ? ConnectorErrorKind.UnknownResult : ConnectorErrorKind.Unavailable,
        _ => ConnectorErrorKind.Invalid,
    };

    private string? Token() => string.IsNullOrWhiteSpace(Options.TokenEnv) ? null : Environment.GetEnvironmentVariable(Options.TokenEnv);

    private ConnectorResult<JsonElement> Fail(ConnectorErrorKind kind, string message) => ConnectorResult.Fail<JsonElement>(Connector, kind, message);

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), System.Text.Encoding.UTF8, "application/json");

    private static string Shorten(string text) => text.Length > 300 ? text[..300] + "…" : text;
}

internal static class Json
{
    public static string Text(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return string.Empty;
            }
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString() ?? string.Empty,
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => current.ToString(),
        };
    }

    public static DateTimeOffset? Date(JsonElement element, params string[] path)
    {
        var text = Text(element, path);
        return DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var value) ? value : null;
    }

    public static IEnumerable<JsonElement> Array(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return [];
            }
        }

        return current.ValueKind == JsonValueKind.Array ? current.EnumerateArray().ToList() : [];
    }
}
