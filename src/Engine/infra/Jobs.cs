using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Infra;

public sealed record Job(string Id, string RunId, string Kind, string RefId, int Tries);

public interface IJobScheduler
{
    Task EnqueueAsync(DbSession session, string runId, string kind, string refId);
}

public interface IJobHandler
{
    string Kind { get; }

    Task<object?> PrepareAsync(DbSession session, Job job);

    Task<object> ExecuteAsync(object input, CancellationToken cancellationToken);

    Task CompleteAsync(DbSession session, Job job, object input, object output);

    Task AbandonAsync(DbSession session, Job job, string reason);
}

public abstract class JobHandler<TInput, TOutput> : IJobHandler
    where TInput : class
    where TOutput : class
{
    public abstract string Kind { get; }

    async Task<object?> IJobHandler.PrepareAsync(DbSession session, Job job) => await PrepareAsync(session, job);

    async Task<object> IJobHandler.ExecuteAsync(object input, CancellationToken cancellationToken) => await ExecuteAsync((TInput)input, cancellationToken);

    Task IJobHandler.CompleteAsync(DbSession session, Job job, object input, object output) => CompleteAsync(session, job, (TInput)input, (TOutput)output);

    public abstract Task AbandonAsync(DbSession session, Job job, string reason);

    protected abstract Task<TInput?> PrepareAsync(DbSession session, Job job);

    protected abstract Task<TOutput> ExecuteAsync(TInput input, CancellationToken cancellationToken);

    protected abstract Task CompleteAsync(DbSession session, Job job, TInput input, TOutput output);
}

internal sealed class JobSignal : IDisposable
{
    private readonly SemaphoreSlim signal = new(0, int.MaxValue);

    public void Dispose() => signal.Dispose();

    public void Wake() => signal.Release();

    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => signal.WaitAsync(timeout, cancellationToken);
}

internal sealed class JobScheduler(TimeProvider clock, JobSignal signal) : IJobScheduler
{
    public async Task EnqueueAsync(DbSession session, string runId, string kind, string refId)
    {
        await session.ExecuteAsync(
            "INSERT INTO jobs (id, run_id, kind, ref_id, status, tries, created_at, updated_at) VALUES (@Id, @RunId, @Kind, @RefId, 'pending', 0, @Now, @Now)",
            new { Id = Ids.New("job"), RunId = runId, Kind = kind, RefId = refId, Now = clock.GetUtcNow() });
        session.AfterCommit.Add(signal.Wake);
    }
}

internal sealed class JobProcessor(Database database, IEnumerable<IJobHandler> handlers, TimeProvider clock, ILogger<JobProcessor> logger)
{
    private const int MaxTries = 3;
    private readonly Dictionary<string, IJobHandler> byKind = handlers.ToDictionary(handler => handler.Kind, StringComparer.Ordinal);

    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var session = await database.BeginAsync(cancellationToken);
        var recovered = await session.ExecuteAsync("UPDATE jobs SET status = 'pending', updated_at = @Now WHERE status = 'running'", new { Now = clock.GetUtcNow() });
        await session.CommitAsync();
        if (recovered > 0)
        {
            EngineLog.RecoveredJobs(logger, recovered);
        }
    }

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        Job? job;
        object? input = null;
        IJobHandler? handler = null;
        await using (var session = await database.BeginAsync(cancellationToken))
        {
            job = await session.SingleAsync(
                """
                UPDATE jobs SET status = 'running', tries = tries + 1, updated_at = @Now
                WHERE id = (SELECT id FROM jobs WHERE status = 'pending' AND (available_at IS NULL OR available_at <= @Now) ORDER BY created_at, id LIMIT 1)
                RETURNING id, run_id, kind, ref_id, tries
                """,
                reader => new Job(reader.Required("id"), reader.Required("run_id"), reader.Required("kind"), reader.Required("ref_id"), (int)reader.Number("tries")),
                new { Now = clock.GetUtcNow() });

            if (job is null)
            {
                return false;
            }

            if (!byKind.TryGetValue(job.Kind, out handler))
            {
                await Finish(session, job, "failed", $"No handler for job kind '{job.Kind}'.");
                await session.CommitAsync();
                return true;
            }

            input = await handler.PrepareAsync(session, job);
            if (input is null)
            {
                await Finish(session, job, "skipped", null);
            }

            await session.CommitAsync();
        }

        if (input is null)
        {
            return true;
        }

        try
        {
            var output = await handler.ExecuteAsync(input, cancellationToken);
            await using var session = await database.BeginAsync(cancellationToken);
            await handler.CompleteAsync(session, job, input, output);
            await Finish(session, job, "done", null);
            await session.CommitAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            EngineLog.JobFailed(logger, exception, job.Id, job.Kind, job.Tries);
            await using var session = await database.BeginAsync(CancellationToken.None);
            if (job.Tries >= MaxTries)
            {
                await Finish(session, job, "failed", exception.Message);
                await handler.AbandonAsync(session, job, exception.Message);
            }
            else
            {
                await session.ExecuteAsync(
                    "UPDATE jobs SET status = 'pending', last_error = @Error, available_at = @At, updated_at = @Now WHERE id = @Id",
                    new { job.Id, Error = exception.Message, At = clock.GetUtcNow().AddSeconds(5 * job.Tries), Now = clock.GetUtcNow() });
            }

            await session.CommitAsync();
        }

        return true;
    }

    private async Task Finish(DbSession session, Job job, string status, string? error) =>
        await session.ExecuteAsync(
            "UPDATE jobs SET status = @Status, last_error = @Error, updated_at = @Now WHERE id = @Id",
            new { job.Id, Status = status, Error = error, Now = clock.GetUtcNow() });
}

internal sealed class JobWorkers(IServiceProvider services, EngineOptions options, JobSignal signal, ILogger<JobWorkers> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var processor = services.GetRequiredService<JobProcessor>();
        await processor.RecoverAsync(stoppingToken);
        EngineLog.StartingWorkers(logger, options.Workers);
        await Task.WhenAll(Enumerable.Range(0, Math.Max(1, options.Workers)).Select(_ => LoopAsync(processor, stoppingToken)));
    }

    private async Task LoopAsync(JobProcessor processor, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await processor.ProcessNextAsync(stoppingToken))
                {
                    await signal.WaitAsync(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                EngineLog.WorkerLoopFailed(logger, exception);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }
}

internal sealed class JobsSchema : ISchema
{
    public string ModuleName => "infra";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS jobs (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            kind TEXT NOT NULL,
            ref_id TEXT NOT NULL,
            status TEXT NOT NULL,
            tries INTEGER NOT NULL,
            available_at TEXT,
            last_error TEXT,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_jobs_status ON jobs (status, created_at);
        """;
}
