namespace TokyoWS.Api;

internal sealed record FlowVersion(long Revision = 1, bool Feedback = true)
{
    public static FlowVersion Read(DataFiles files) => files.Read<FlowVersion>("flow", "active") ?? new FlowVersion();
}

internal sealed record FlowEdit(long Revision, bool? Feedback);

internal static class FlowEditor
{
    public static void MapFlowEditor(this WebApplication app)
    {
        var flow = app.Feature("/api/flow", "Flow");
        flow.MapGet("", (DataFiles files, WorkflowSamples samples) =>
            files.Access(() => View(FlowVersion.Read(files), samples)));
        flow.MapPut("", Save);
    }

    private static IResult Save(FlowEdit edit, DataFiles files, WorkflowSamples samples)
    {
        if (edit.Feedback is not { } feedback)
        {
            return Results.BadRequest();
        }

        return files.Access<IResult>(() =>
        {
            var current = FlowVersion.Read(files);
            if (current.Revision != edit.Revision)
            {
                return Results.Conflict();
            }

            if (current.Feedback == feedback)
            {
                return View(current, samples);
            }

            var version = new FlowVersion(current.Revision + 1, feedback);
            files.Save("flow", "active", version);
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
