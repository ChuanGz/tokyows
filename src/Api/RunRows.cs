using TokyoWS.Core;

namespace TokyoWS.Api;

internal static class RunRows
{
    public const string Schema = """
        CREATE TABLE runs (
            id TEXT PRIMARY KEY,
            sample TEXT NOT NULL,
            feedback INTEGER NOT NULL,
            state TEXT NOT NULL,
            gate TEXT NULL,
            report TEXT NOT NULL,
            updated_at TEXT NOT NULL);
        CREATE INDEX runs_by_update ON runs (updated_at DESC, id);
        CREATE TABLE run_events (
            run_id TEXT NOT NULL REFERENCES runs (id) ON DELETE CASCADE,
            sequence INTEGER NOT NULL,
            at TEXT NOT NULL,
            kind TEXT NOT NULL,
            label TEXT NOT NULL,
            detail TEXT NOT NULL,
            attempt_id TEXT NULL UNIQUE,
            PRIMARY KEY (run_id, sequence));
        CREATE TABLE run_decisions (
            run_id TEXT NOT NULL REFERENCES runs (id) ON DELETE CASCADE,
            gate TEXT NOT NULL,
            approved INTEGER NOT NULL,
            decided_at TEXT NOT NULL,
            PRIMARY KEY (run_id, gate));
        """;

    private sealed record RunRow(Sample Sample, bool Feedback, RunReport Report, DateTimeOffset UpdatedAt);

    public static void Insert(StoreSession session, ReplayRunRecord record)
    {
        session.Execute("""
            INSERT INTO runs (id, sample, feedback, state, gate, report, updated_at)
            VALUES ($id, $sample, $feedback, $state, $gate, $report, $updated)
            """, Columns(record));
        AddEvents(session, record, 0);
    }

    public static void Decide(StoreSession session, ReplayRunRecord record, int knownEvents, string gate, bool approved)
    {
        session.Execute("""
            UPDATE runs SET state = $state, gate = $gate, report = $report, updated_at = $updated
            WHERE id = $id
            """, Columns(record));
        session.Execute("""
            INSERT INTO run_decisions (run_id, gate, approved, decided_at)
            VALUES ($id, $gate, $approved, $at)
            """, ("$id", StoreSession.Key(record.Id)), ("$gate", gate), ("$approved", approved), ("$at", record.UpdatedAt));
        AddEvents(session, record, knownEvents);
    }

    public static ReplayRunRecord? Load(StoreSession session, Guid id)
    {
        var key = ("$id", (object?)StoreSession.Key(id));
        var run = session.Find("SELECT sample, feedback, report, updated_at FROM runs WHERE id = $id", row => new RunRow(
            StoreSession.FromJson<Sample>(row.GetString(0)),
            row.GetBoolean(1),
            StoreSession.FromJson<RunReport>(row.GetString(2)),
            row.GetDateTimeOffset(3)), key);
        if (run is null)
        {
            return null;
        }

        var timeline = session.Query("""
            SELECT sequence, at, kind, label, detail, attempt_id FROM run_events
            WHERE run_id = $id ORDER BY sequence
            """, row => new ReplayRunEvent(
            row.GetInt32(0),
            row.GetDateTimeOffset(1),
            row.GetString(2),
            row.GetString(3),
            row.GetString(4),
            row.IsDBNull(5) ? null : Guid.Parse(row.GetString(5))), key);
        var decisions = session.Query("SELECT gate, approved FROM run_decisions WHERE run_id = $id",
            row => (Gate: row.GetString(0), Approved: row.GetBoolean(1)), key)
            .ToDictionary(item => item.Gate, item => item.Approved, StringComparer.Ordinal);

        return new ReplayRunRecord(id, run.Sample, run.UpdatedAt, run.Report, decisions, timeline.ToArray(), run.Feedback);
    }

    public static IReadOnlyList<ReplayRunRecord> Recent(StoreSession session, int limit) =>
        session.Query("SELECT id FROM runs ORDER BY updated_at DESC, id LIMIT $limit",
            row => Guid.Parse(row.GetString(0)), ("$limit", limit))
        .Select(id => Load(session, id) ?? throw new StorageUnavailableException())
        .ToArray();

    private static (string Name, object? Value)[] Columns(ReplayRunRecord record) =>
    [
        ("$id", StoreSession.Key(record.Id)),
        ("$sample", StoreSession.ToJson(record.Sample)),
        ("$feedback", record.Feedback ?? true),
        ("$state", record.Report.State.ToString()),
        ("$gate", record.Report.Gate),
        ("$report", StoreSession.ToJson(record.Report)),
        ("$updated", record.UpdatedAt),
    ];

    private static void AddEvents(StoreSession session, ReplayRunRecord record, int from)
    {
        foreach (var item in record.Timeline.Skip(from))
        {
            session.Execute("""
                INSERT INTO run_events (run_id, sequence, at, kind, label, detail, attempt_id)
                VALUES ($id, $sequence, $at, $kind, $label, $detail, $attempt)
                """,
                ("$id", StoreSession.Key(record.Id)),
                ("$sequence", item.Sequence),
                ("$at", item.At),
                ("$kind", item.Kind),
                ("$label", item.Label),
                ("$detail", item.Detail),
                ("$attempt", item.AttemptId is { } attempt ? StoreSession.Key(attempt) : null));
        }
    }
}
