using Microsoft.Extensions.Logging;

namespace TokyoWS.Engine.Infra;

internal static partial class EngineLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Recovered {Count} interrupted job(s).")]
    public static partial void RecoveredJobs(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {JobId} ({Kind}) failed on try {Try}.")]
    public static partial void JobFailed(ILogger logger, Exception exception, string jobId, string kind, int @try);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting {Count} job worker(s).")]
    public static partial void StartingWorkers(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job worker loop error.")]
    public static partial void WorkerLoopFailed(ILogger logger, Exception exception);
}
