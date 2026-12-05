using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Webex.Client;

internal sealed class WebexConnector(PlatformClient client) : INotifier
{
    public const string SendNotification = "send-notification";

    public async Task<ConnectorResult<DeliveryReceipt>> SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        var room = string.IsNullOrWhiteSpace(notification.Channel) ? client.Options.RoomId : notification.Channel;
        if (string.IsNullOrWhiteSpace(room))
        {
            return ConnectorResult.Fail<DeliveryReceipt>("webex", ConnectorErrorKind.Invalid, "No Webex room is configured.");
        }

        var response = await client.PostAsync(SendNotification, "v1/messages", new { roomId = room, markdown = notification.Markdown }, cancellationToken);
        if (!response.IsSuccess)
        {
            return ConnectorResult.Fail<DeliveryReceipt>(response.Error!);
        }

        return ConnectorResult.Ok<DeliveryReceipt>(new DeliveryReceipt(
            room,
            Json.Text(response.Value, "id"),
            Json.Date(response.Value, "created") ?? DateTimeOffset.UtcNow));
    }
}
