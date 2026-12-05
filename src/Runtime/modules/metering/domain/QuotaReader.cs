using System.Collections.Concurrent;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;

namespace TokyoWS.Runtime.Modules.Metering.Domain;

internal sealed class QuotaReader(RuntimeOptions options, IProcessRunner processes, TimeProvider clock) : IQuotaReader
{
    private readonly ConcurrentDictionary<string, QuotaReading> cache = new(StringComparer.OrdinalIgnoreCase);

    public async Task<QuotaReading> ReadAsync(string provider, bool refresh, CancellationToken cancellationToken)
    {
        var now = clock.GetLocalNow();
        if (!refresh && cache.TryGetValue(provider, out var cached) && now - cached.CapturedAt < options.QuotaCacheTtl)
        {
            return cached;
        }

        var reading = await ProbeAsync(provider, now, cancellationToken);
        cache[provider] = reading;
        return reading;
    }

    private async Task<QuotaReading> ProbeAsync(string provider, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!options.QuotaCommands.TryGetValue(provider, out var command) || command.Count == 0)
        {
            return Unavailable(provider, now, $"No quota command is configured for '{provider}'. Its CLI reports quota only in an interactive session.");
        }

        var outcome = await processes.RunAsync(new ProcessSpec(command[0], command.Skip(1).ToList(), options.ScratchDirectory, TimeSpan.FromSeconds(30)), cancellationToken);
        if (!outcome.Succeeded)
        {
            var reason = outcome.StartError ?? (outcome.TimedOut ? "it timed out" : $"it exited with code {outcome.ExitCode}");
            return Unavailable(provider, now, $"The quota command failed: {reason}.");
        }

        var (fiveHour, weekly) = QuotaParser.Parse(outcome.StandardOutput + "\n" + outcome.StandardError, now, provider == "gemini" ? "Gemini Models" : null);
        return fiveHour is null && weekly is null
            ? Unavailable(provider, now, "The quota command printed no 5-hour or weekly window.")
            : new QuotaReading(provider, fiveHour, weekly, UsageProvenance.Reported, now, null);
    }

    private static QuotaReading Unavailable(string provider, DateTimeOffset now, string detail) =>
        new(provider, null, null, UsageProvenance.Unavailable, now, detail);
}
