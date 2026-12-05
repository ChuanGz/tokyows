namespace TokyoWS.Api;

internal sealed record PoolCandidate(string Key, string Label, bool Available);

internal sealed record PoolCatalog(long Revision, IReadOnlyList<PoolCandidate> Candidates)
{
    public PoolCandidate? Select() => Candidates.FirstOrDefault(candidate => candidate.Available);

    public static PoolCatalog Read(DataFiles files) => files.Read<PoolCatalog>("pool", "active") ?? new PoolCatalog(1, [
        new PoolCandidate("primary", "Primary replay", true),
        new PoolCandidate("backup", "Backup replay", true),
    ]);
}

internal sealed record PoolEdit(long Revision, bool? Available);

internal static class PoolBoard
{
    public static void MapPoolBoard(this WebApplication app)
    {
        var pool = app.Feature("/api/pool", "Pool");
        pool.MapGet("", (DataFiles files) => files.Access(() => View(PoolCatalog.Read(files))));
        pool.MapPut("/{key}", Save);
    }

    private static IResult Save(string key, PoolEdit edit, DataFiles files)
    {
        if (edit.Available is not { } available)
        {
            return Results.BadRequest();
        }

        return files.Access<IResult>(() =>
        {
            var catalog = PoolCatalog.Read(files);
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
            files.Save("pool", "active", updated);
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
