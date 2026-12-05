namespace TokyoWS.Api;

internal sealed record PoolCandidate(string Key, string Label, bool Available);

internal sealed record PoolCatalog(long Revision, IReadOnlyList<PoolCandidate> Candidates)
{
    public PoolCandidate? Select() => Candidates.FirstOrDefault(candidate => candidate.Available);

    public const string Schema = """
        CREATE TABLE pool_versions (
            revision INTEGER PRIMARY KEY,
            saved_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
        CREATE TABLE pool_candidates (
            revision INTEGER NOT NULL REFERENCES pool_versions (revision),
            position INTEGER NOT NULL,
            key TEXT NOT NULL,
            label TEXT NOT NULL,
            available INTEGER NOT NULL,
            PRIMARY KEY (revision, key));
        """;

    private static readonly PoolCatalog Default = new(1, [
        new PoolCandidate("primary", "Primary replay", true),
        new PoolCandidate("backup", "Backup replay", true),
    ]);

    public static PoolCatalog Read(StoreSession session)
    {
        var candidates = session.Query("""
            SELECT revision, key, label, available FROM pool_candidates
            WHERE revision = (SELECT MAX(revision) FROM pool_versions)
            ORDER BY position
            """, row => (Revision: row.GetInt64(0), Candidate: new PoolCandidate(row.GetString(1), row.GetString(2), row.GetBoolean(3))));
        return candidates.Count == 0 ? Default : new PoolCatalog(candidates[0].Revision, candidates.Select(item => item.Candidate).ToArray());
    }

    public void Save(StoreSession session)
    {
        session.Execute("INSERT INTO pool_versions (revision) VALUES ($revision)", ("$revision", Revision));
        foreach (var (candidate, position) in Candidates.Select((candidate, position) => (candidate, position)))
        {
            session.Execute("""
                INSERT INTO pool_candidates (revision, position, key, label, available)
                VALUES ($revision, $position, $key, $label, $available)
                """, ("$revision", Revision), ("$position", position), ("$key", candidate.Key), ("$label", candidate.Label), ("$available", candidate.Available));
        }
    }
}

internal sealed record PoolEdit(long Revision, bool? Available);

internal static class PoolBoard
{
    public static void MapPoolBoard(this WebApplication app)
    {
        var pool = app.Feature("/api/pool", "Pool");
        pool.MapGet("", (WorkbenchStore store) => store.Access(session => View(PoolCatalog.Read(session))));
        pool.MapPut("/{key}", Save);
    }

    private static IResult Save(string key, PoolEdit edit, WorkbenchStore store)
    {
        if (edit.Available is not { } available)
        {
            return Results.BadRequest();
        }

        return store.Access<IResult>(session =>
        {
            var catalog = PoolCatalog.Read(session);
            if (catalog.Revision != edit.Revision)
            {
                return Results.Conflict();
            }

            var candidate = catalog.Candidates.FirstOrDefault(item => item.Key == key);
            if (candidate is null)
            {
                return Results.NotFound();
            }

            if (candidate.Available == available)
            {
                return View(catalog);
            }

            var updated = new PoolCatalog(catalog.Revision + 1,
                catalog.Candidates.Select(item => item.Key == key ? item with { Available = available } : item).ToArray());
            updated.Save(session);
            return View(updated);
        });
    }

    private static IResult View(PoolCatalog catalog) => Results.Ok(new
    {
        catalog.Revision,
        catalog.Candidates,
        selected = catalog.Select()?.Key,
    });
}
