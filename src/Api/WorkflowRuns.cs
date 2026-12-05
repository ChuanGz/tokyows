using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record RunEvent(int Sequence, DateTimeOffset At, string Kind, string Label, string Detail, Guid? AttemptId = null);

internal sealed record RunView(Guid Id, string Project, string Title, DateTimeOffset UpdatedAt, RunReport Report, IReadOnlyList<RunEvent> Timeline);

internal sealed record RunRecord(Guid Id, Sample Sample, DateTimeOffset UpdatedAt, RunReport Report, Dictionary<string, bool> Decisions, RunEvent[] Timeline, bool? Feedback = null)
{
    public RunView View() => new(Id, Sample.Project, Sample.Title, UpdatedAt, Report, Timeline);
}

internal sealed class WorkflowRuns(DataFiles files, TimeProvider clock, IConfiguration configuration)
{
    private const string Area = "runs";

    public RunView? Start(Sample sample) => files.Access<RunView?>(() =>
    {
        var routed = WorkbenchFeatures.Enabled(configuration, "Pool");
        var route = routed ? PoolCatalog.Read(files).Select() : null;
        if (routed && route is null)
        {
            return null;
        }

        var id = Guid.NewGuid();
        var at = clock.GetUtcNow();
        var version = FlowVersion.Read(files);
        var run = sample.BuildFlow(version.Feedback).Start();
        var events = new List<RunEvent>();
        Append(events, at, "started", "Run started", route is null ? sample.Request : $"{sample.Request} Route: {route.Label}.");
        AppendStages(events, run.Report, 0, at);

        var record = new RunRecord(id, sample, at, run.Report, new Dictionary<string, bool>(StringComparer.Ordinal), events.ToArray(), version.Feedback);
        files.Save(Area, id.ToString("N"), record);
        return record.View();
    });

    public RunView? Find(Guid id) =>
        files.Access(() => files.Read<RunRecord>(Area, id.ToString("N"))?.View());

    public IReadOnlyList<RunView> Recent(int limit = 50) =>
        files.Access(() => files.List<RunRecord>(Area, limit).Select(record => record.View()).ToArray());

    public (RunView? View, bool Conflict) Decide(Guid id, string gate, bool approved) =>
        files.Access<(RunView?, bool)>(() =>
        {
            var key = id.ToString("N");
            var record = files.Read<RunRecord>(Area, key);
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
            files.Save(Area, key, updated);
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
