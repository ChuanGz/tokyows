using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record ReplayRunEvent(int Sequence, DateTimeOffset At, string Kind, string Label, string Detail, Guid? AttemptId = null);

internal sealed record ReplayRunView(Guid Id, string Project, string Title, DateTimeOffset UpdatedAt, RunReport Report, IReadOnlyList<ReplayRunEvent> Timeline);

internal sealed record ReplayRunRecord(Guid Id, Sample Sample, DateTimeOffset UpdatedAt, RunReport Report, Dictionary<string, bool> Decisions, ReplayRunEvent[] Timeline, bool? Feedback = null)
{
    public ReplayRunView View() => new(Id, Sample.Project, Sample.Title, UpdatedAt, Report, Timeline);
}

internal sealed class WorkflowRuns(WorkbenchStore store, TimeProvider clock)
{
    public ReplayRunView Start(Sample sample) => store.Access(session =>
    {
        var id = Guid.NewGuid();
        var at = clock.GetUtcNow();
        var run = sample.BuildFlow().Start();
        var events = new List<ReplayRunEvent>();
        Append(events, at, "started", "Run started", sample.Request);
        AppendStages(events, run.Report, 0, at);

        var record = new ReplayRunRecord(id, sample, at, run.Report, new Dictionary<string, bool>(StringComparer.Ordinal), events.ToArray(), true);
        RunRows.Insert(session, record);
        return record.View();
    });

    public ReplayRunView? Find(Guid id) =>
        store.Access(session => RunRows.Load(session, id)?.View());

    public IReadOnlyList<ReplayRunView> Recent(int limit = 50) =>
        store.Access(session => RunRows.Recent(session, limit).Select(record => record.View()).ToArray());

    public (ReplayRunView? View, bool Conflict) Decide(Guid id, string gate, bool approved) =>
        store.Access<(ReplayRunView?, bool)>(session =>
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
            var events = new List<ReplayRunEvent>(record.Timeline);
            Append(events, at, "decision", approved ? "Plan approved" : "Plan rejected", gate);
            AppendStages(events, report, record.Report.Steps.Count, at);
            record.Decisions.Add(gate, approved);

            var updated = record with { UpdatedAt = at, Report = report, Timeline = events.ToArray() };
            RunRows.Decide(session, updated, record.Timeline.Length, gate, approved);
            return (updated.View(), false);
        });

    private static void AppendStages(List<ReplayRunEvent> events, RunReport report, int from, DateTimeOffset at)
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

    private static void Append(List<ReplayRunEvent> events, DateTimeOffset at, string kind, string label, string detail, Guid? attemptId = null) =>
        events.Add(new ReplayRunEvent(events.Count + 1, at, kind, label, detail, attemptId));
}
