using Microsoft.Extensions.Caching.Memory;
using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record RunView(Guid Id, RunReport Report);

internal sealed class WorkflowRuns(IMemoryCache cache)
{
    public RunView? Start(Flow flow)
    {
        var id = Guid.NewGuid();
        var run = flow.Start();
        var options = new MemoryCacheEntryOptions()
            .SetSize(1)
            .SetAbsoluteExpiration(TimeSpan.FromMinutes(30));
        cache.Set(id, new Entry(run), options);
        return cache.TryGetValue(id, out _) ? new RunView(id, run.Report) : null;
    }

    public RunView? Find(Guid id)
    {
        var entry = cache.Get<Entry>(id);
        if (entry is null)
        {
            return null;
        }

        lock (entry.Sync)
        {
            return new RunView(id, entry.Run.Report);
        }
    }

    public (RunView? View, bool Conflict) Decide(Guid id, string gate, bool approved)
    {
        var entry = cache.Get<Entry>(id);
        if (entry is null)
        {
            return (null, false);
        }

        lock (entry.Sync)
        {
            if (entry.Decisions.TryGetValue(gate, out var previous))
            {
                return previous == approved ? (new RunView(id, entry.Run.Report), false) : (null, true);
            }

            if (entry.Run.Report.Gate != gate)
            {
                return (null, true);
            }

            var report = entry.Run.Decide(approved);
            entry.Decisions.Add(gate, approved);
            return (new RunView(id, report), false);
        }
    }

    private sealed class Entry(FlowRun run)
    {
        public Lock Sync { get; } = new();
        public FlowRun Run { get; } = run;
        public Dictionary<string, bool> Decisions { get; } = new(StringComparer.Ordinal);
    }
}
