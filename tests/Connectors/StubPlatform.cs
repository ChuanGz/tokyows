using System.Net;
using System.Text;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Tests;

internal sealed class StubPlatform : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> respond;

    public StubPlatform(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> respond) => this.respond = respond;

    public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

    public static PlatformClient Client(string connector, StubPlatform handler, string[] permitted, bool enabled = true, bool withToken = true, string? roomId = null)
    {
        var tokenEnv = $"TOKYOWS_TEST_{Guid.NewGuid():N}";
        if (withToken)
        {
            Environment.SetEnvironmentVariable(tokenEnv, "test-token");
        }

        var options = new PlatformOptions
        {
            Enabled = enabled,
            BaseUrl = "https://platform.example",
            TokenEnv = tokenEnv,
            PermittedOperations = permitted,
            RoomId = roomId,
        };
        return new PlatformClient(connector, options, new HttpClient(handler));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        var (status, text) = respond(request);
        return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    }
}
