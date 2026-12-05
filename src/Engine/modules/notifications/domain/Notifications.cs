using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Notifications.Contract;

namespace TokyoWS.Engine.Modules.Notifications.Domain;

internal sealed class Notifications(IJobScheduler jobs, EngineOptions options, TimeProvider clock)
    : INotifications,
      IEventListener<AlertRaised>,
      IEventListener<DecisionRequested>,
      IEventListener<GateOpened>
{
    public const string JobKind = "notify";

    public Task HandleAsync(DbSession session, AlertRaised engineEvent) =>
        QueueAsync(session, engineEvent.RunId, $"Alert: {engineEvent.Title}", $"**TokyoWS alert — {engineEvent.Title}**\n\n{engineEvent.Parties}\n\n{engineEvent.Impact}\n\n**Action:** {engineEvent.ActionNeeded}");

    public Task HandleAsync(DbSession session, DecisionRequested engineEvent) =>
        QueueAsync(session, engineEvent.RunId, $"Decision: {engineEvent.Question}", $"**TokyoWS needs a decision** ({engineEvent.RequestedBy})\n\n{engineEvent.Question}\n\n**Recommended:** {engineEvent.Recommendation}\n\n**If not decided:** {engineEvent.WaitingWork} waits.");

    public Task HandleAsync(DbSession session, GateOpened engineEvent) =>
        QueueAsync(
            session,
            engineEvent.RunId,
            engineEvent.GateKey == GateKeys.CompletionConfirmation ? "Ready for completion" : $"Approval: {engineEvent.StageKey}",
            $"**TokyoWS is waiting for {options.OperatorLabel}**: {(engineEvent.GateKey == GateKeys.CompletionConfirmation ? "confirm completion" : $"approve {engineEvent.StageKey}")}.\n\n{engineEvent.Summary}");

    public Task<IReadOnlyList<NotificationRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM notifications WHERE run_id = @RunId ORDER BY created_at", Map, new { RunId = runId });

    internal static Task<NotificationRecord?> GetAsync(DbSession session, string id) =>
        session.SingleAsync("SELECT * FROM notifications WHERE id = @Id", Map, new { Id = id });

    internal Task MarkAsync(DbSession session, string id, NotificationStatus status, string? messageId, string? error) =>
        session.ExecuteAsync(
            "UPDATE notifications SET status = @Status, message_id = @MessageId, error = @Error, sent_at = @Now WHERE id = @Id",
            new { Id = id, Status = status, MessageId = messageId, Error = error, Now = clock.GetUtcNow() });

    private async Task QueueAsync(DbSession session, string runId, string subject, string markdown)
    {
        if (string.IsNullOrWhiteSpace(options.NotificationChannel))
        {
            return;
        }

        var id = Ids.New("ntf");
        await session.ExecuteAsync(
            "INSERT INTO notifications (id, run_id, channel, subject, markdown, status, created_at) VALUES (@Id, @RunId, @Channel, @Subject, @Markdown, @Status, @Now)",
            new { Id = id, RunId = runId, Channel = options.NotificationChannel, Subject = subject, Markdown = markdown, Status = NotificationStatus.Pending, Now = clock.GetUtcNow() });
        await jobs.EnqueueAsync(session, runId, JobKind, id);
    }

    private static NotificationRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("channel"),
        reader.Required("subject"),
        reader.Required("markdown"),
        reader.Enum<NotificationStatus>("status"),
        reader.Text("message_id"),
        reader.Text("error"),
        reader.Time("created_at"),
        reader.NullableTime("sent_at"));
}

internal sealed class NotifyJobHandler(Notifications notifications, INotifier notifier, IEventBus events)
    : JobHandler<NotificationRecord, ConnectorResult<DeliveryReceipt>>
{
    public override string Kind => Notifications.JobKind;

    protected override async Task<NotificationRecord?> PrepareAsync(DbSession session, Job job)
    {
        var record = await Notifications.GetAsync(session, job.RefId);
        return record?.Status == NotificationStatus.Pending ? record : null;
    }

    protected override Task<ConnectorResult<DeliveryReceipt>> ExecuteAsync(NotificationRecord input, CancellationToken cancellationToken) =>
        notifier.SendAsync(new Notification(input.Channel, input.Markdown), cancellationToken);

    protected override async Task CompleteAsync(DbSession session, Job job, NotificationRecord input, ConnectorResult<DeliveryReceipt> output)
    {
        if (output.IsSuccess)
        {
            await notifications.MarkAsync(session, input.Id, NotificationStatus.Sent, output.Value!.MessageId, null);
            await events.PublishAsync(session, new NotificationSent(input.RunId, input.Id, input.Channel, input.Subject));
            return;
        }

        await notifications.MarkAsync(session, input.Id, NotificationStatus.Failed, null, output.Error!.ToString());
        await events.PublishAsync(session, new NotificationFailed(input.RunId, input.Id, input.Channel, output.Error.ToString()));
    }

    public override async Task AbandonAsync(DbSession session, Job job, string reason)
    {
        var record = await Notifications.GetAsync(session, job.RefId);
        if (record is not null)
        {
            await notifications.MarkAsync(session, record.Id, NotificationStatus.Failed, null, reason);
            await events.PublishAsync(session, new NotificationFailed(record.RunId, record.Id, record.Channel, reason));
        }
    }
}
