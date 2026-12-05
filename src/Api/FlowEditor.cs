namespace TokyoWS.Api;

internal sealed record FlowVersion(long Revision = 1, bool Feedback = true)
{
    public const string Schema = """
        CREATE TABLE flow_versions (
            revision INTEGER PRIMARY KEY,
            feedback INTEGER NOT NULL,
            saved_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
        """;

    public static FlowVersion Read(StoreSession session) => session.Find(
        "SELECT revision, feedback FROM flow_versions ORDER BY revision DESC LIMIT 1",
        row => new FlowVersion(row.GetInt64(0), row.GetBoolean(1))) ?? new FlowVersion();

    public void Save(StoreSession session) => session.Execute(
        "INSERT INTO flow_versions (revision, feedback) VALUES ($revision, $feedback)",
        ("$revision", Revision), ("$feedback", Feedback));
}

internal sealed record FlowEdit(long Revision, bool? Feedback);

internal static class FlowEditor
{
    public static void MapFlowEditor(this WebApplication app)
    {
        var flow = app.Feature("/api/flow", "Flow");
        flow.MapGet("", (WorkbenchStore store, WorkflowSamples samples) =>
            store.Access(session => View(FlowVersion.Read(session), samples)));
        flow.MapPut("", Save);
    }

    private static IResult Save(FlowEdit edit, WorkbenchStore store, WorkflowSamples samples)
    {
        if (edit.Feedback is not { } feedback)
        {
            return Results.BadRequest();
        }

        return store.Access<IResult>(session =>
        {
            var current = FlowVersion.Read(session);
            if (current.Revision != edit.Revision)
            {
                return Results.Conflict();
            }

            if (current.Feedback == feedback)
            {
                return View(current, samples);
            }

            var version = new FlowVersion(current.Revision + 1, feedback);
            version.Save(session);
            return View(version, samples);
        });
    }

    private static IResult View(FlowVersion version, WorkflowSamples samples)
    {
        var sample = samples.All.FirstOrDefault();
        return sample is null ? Results.NotFound() : Results.Ok(new
        {
            version.Revision,
            version.Feedback,
            steps = sample.BuildFlow(version.Feedback).Describe(),
        });
    }
}
