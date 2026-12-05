namespace TokyoWS.Connectors.Contract;

public sealed record Notification(string Channel, string Markdown);

public sealed record DeliveryReceipt(string Channel, string MessageId, DateTimeOffset Delivered);

public interface INotifier
{
    Task<ConnectorResult<DeliveryReceipt>> SendAsync(Notification notification, CancellationToken cancellationToken);
}
