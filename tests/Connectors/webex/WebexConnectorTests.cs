using System.Net;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Tests;
using TokyoWS.Connectors.Webex.Client;

namespace TokyoWS.Connectors.Webex.Tests;

public sealed class WebexConnectorTests
{
    [Fact]
    public async Task ANotificationIsPostedToTheRoomAsMarkdown()
    {
        var platform = new StubPlatform(_ => (HttpStatusCode.OK, """{ "id": "msg-1", "created": "2026-12-02T10:00:00Z" }"""));
        var webex = new WebexConnector(StubPlatform.Client("webex", platform, [WebexConnector.SendNotification]));

        var result = await webex.SendAsync(new Notification("room-1", "**Alert**"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("msg-1", result.Value!.MessageId);
        var (request, body) = Assert.Single(platform.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v1/messages", request.RequestUri!.AbsolutePath);
        Assert.Contains("\"roomId\":\"room-1\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendingNeedsTheSendPermission()
    {
        var platform = new StubPlatform(_ => (HttpStatusCode.OK, "{}"));
        var webex = new WebexConnector(StubPlatform.Client("webex", platform, ["read"]));

        var result = await webex.SendAsync(new Notification("room-1", "hi"), CancellationToken.None);

        Assert.Equal(ConnectorErrorKind.NotPermitted, result.Error!.Kind);
        Assert.Empty(platform.Requests);
    }

    [Fact]
    public async Task AServerErrorOnASendIsAnUnknownResultNotASafeRetry()
    {
        var webex = new WebexConnector(StubPlatform.Client("webex", new StubPlatform(_ => (HttpStatusCode.InternalServerError, "{}")), [WebexConnector.SendNotification]));

        var result = await webex.SendAsync(new Notification("room-1", "hi"), CancellationToken.None);

        Assert.Equal(ConnectorErrorKind.UnknownResult, result.Error!.Kind);
    }
}
