using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record RunEvent(int Sequence, DateTimeOffset At, string Kind, string Label, string Detail, Guid? AttemptId = null);

internal sealed record RunView(Guid Id, string Project, string Title, DateTimeOffset UpdatedAt, RunReport Report, IReadOnlyList<RunEvent> Timeline);

internal sealed record RunRecord(Guid Id, Sample Sample, DateTimeOffset UpdatedAt, RunReport Report, Dictionary<string, bool> Decisions, RunEvent[] Timeline, bool? Feedback = null)
{
    public RunView View() => new(Id, Sample.Project, Sample.Title, UpdatedAt, Report, Timeline);
}

internal sealed class WorkflowRuns(WorkbenchStore store, TimeProvider clock, IConfiguration configuration)
{
    public RunView? Start(Sample sample) => store.Access<RunView?>(session =>
    {
        var routed = WorkbenchFeatures.Enabled(configuration, "Pool");
        var route = routed ? PoolCatalog.Read(session).Select() : null;
        if (routed && route is null)
        {
            return null;
        }

        var id = Guid.NewGuid();
        var at = clock.GetUtcNow();
        var version = FlowVersion.Read(session);
        var run = sample.BuildFlow(version.Feedback).Start();
        var events = new List<RunEvent>();
        Append(events, at, "started", "Run started", route is null ? sample.Request : $"{sample.Request} Route: {route.Label}.");
        AppendStages(events, run.Report, 0, at);

        var record = new RunRecord(id, sample, at, run.Report, new Dictionary<string, bool>(StringComparer.Ordinal), events.ToArray(), version.Feedback);
        RunRows.Insert(session, record);
        return record.View();
    });

    public RunView? Find(Guid id) =>
        store.Access(session => RunRows.Load(session, id)?.View());

    public IReadOnlyList<RunView> Recent(int limit = 50) =>
        store.Access(session => RunRows.Recent(session, limit).Select(record => record.View()).ToArray());

    public (RunView? View, bool Conflict) Decide(Guid id, string gate, bool approved) =>
        store.Access<(RunView?, bool)>(session =>
        {
            var record = RunRows.Load(session, id);
            if (record is null)
            {
                return (null, false);
            }

            if (record.Decisions.TryGetValue(gate, out var previous))
            {
                return previous == approved ? (record.View(), false) : (null, true);
            }

            if (record.Report.Gate != gate)
            {
                return (null, true);
            }

            var run = record.Sample.BuildFlow(record.Feedback ?? true).Resume(record.Report);
            var report = run.Decide(approved);
            var at = clock.GetUtcNow();
            var events = new List<RunEvent>(record.Timeline);
            Append(events, at, "decision", approved ? "Plan approved" : "Plan rejected", gate);
            AppendStages(events, report, record.Report.Steps.Count, at);
            record.Decisions.Add(gate, approved);

            var updated = record with { UpdatedAt = at, Report = report, Timeline = events.ToArray() };
            RunRows.Decide(session, updated, record.Timeline.Length, gate, approved);
            return (updated.View(), false);
        });

    private static void AppendStages(List<RunEvent> events, RunReport report, int from, DateTimeOffset at)
    {
        foreach (var step in report.Steps.Skip(from))
        {
            Append(events, at, step.Result.Passed ? "stage" : "failed", step.Label, step.Result.Detail, Guid.NewGuid());
        }

        if (report.Gate is { } gate)
        {
            Append(events, at, "gate", "Waiting for approval", gate);
        }
    }

    private static void Append(List<RunEvent> events, DateTimeOffset at, string kind, string label, string detail, Guid? attemptId = null) =>
        events.Add(new RunEvent(events.Count + 1, at, kind, label, detail, attemptId));
}
