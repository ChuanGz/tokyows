using Microsoft.Extensions.DependencyInjection;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Infra;

public interface IEventListener<in TEvent>
    where TEvent : IEngineEvent
{
    Task HandleAsync(DbSession session, TEvent engineEvent);
}

public interface IEventBus
{
    Task PublishAsync<TEvent>(DbSession session, TEvent engineEvent)
        where TEvent : IEngineEvent;
}

internal sealed class EventBus(IServiceProvider services, TimeProvider clock) : IEventBus
{
    private const int MaxDepth = 16;

    private static readonly AsyncLocal<int> Depth = new();

    public async Task PublishAsync<TEvent>(DbSession session, TEvent engineEvent)
        where TEvent : IEngineEvent
    {
        var current = Depth.Value + 1;
        if (current > MaxDepth)
        {
            throw new InvalidOperationException($"Event cascade deeper than {MaxDepth} at '{engineEvent.Type}'. A handler loop is likely.");
        }

        Depth.Value = current;
        await session.ExecuteAsync(
            """
            INSERT INTO event_log (run_id, seq, type, payload, occurred_at)
            VALUES (@RunId, COALESCE((SELECT MAX(seq) FROM event_log WHERE run_id = @RunId), 0) + 1, @Type, @Payload, @At)
            """,
            new { engineEvent.RunId, engineEvent.Type, Payload = EngineJson.Serialize<object>(engineEvent), At = clock.GetUtcNow() });

        foreach (var handler in services.GetServices<IEventListener<TEvent>>())
        {
            await handler.HandleAsync(session, engineEvent);
        }
    }
}

internal sealed class EventLogSchema : ISchema
{
    public string ModuleName => "infra";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS event_log (
            run_id TEXT NOT NULL,
            seq INTEGER NOT NULL,
            type TEXT NOT NULL,
            payload TEXT NOT NULL,
            occurred_at TEXT NOT NULL,
            PRIMARY KEY (run_id, seq)
        );
        """;
}
