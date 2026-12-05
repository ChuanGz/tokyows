using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Notifications.Contract;

public enum NotificationStatus
{
    Pending,
    Sent,
    Failed,
}

public sealed record NotificationRecord(string Id, string RunId, string Channel, string Subject, string Markdown, NotificationStatus Status, string? MessageId, string? Error, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);

public interface INotifications
{
    Task<IReadOnlyList<NotificationRecord>> ForRunAsync(DbSession session, string runId);
}

public sealed record NotificationSent(string RunId, string NotificationId, string Channel, string Subject) : IEngineEvent
{
    public string Type => "notifications.sent";
}

public sealed record NotificationFailed(string RunId, string NotificationId, string Channel, string Error) : IEngineEvent
{
    public string Type => "notifications.failed";
}
