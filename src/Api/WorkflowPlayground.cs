namespace TokyoWS.Api;

internal sealed record Decision(string? Gate, bool? Approved);

internal static class WorkflowPlayground
{
    public static void MapWorkflowPlayground(this WebApplication app)
    {
        app.MapGet("/api/features", () => new
        {
            workflowPlayground = WorkbenchFeatures.Enabled(app.Configuration, "WorkflowPlayground"),
            runHistory = WorkbenchFeatures.Enabled(app.Configuration, "RunHistory"),
            home = WorkbenchFeatures.Enabled(app.Configuration, "Home"),
            flow = WorkbenchFeatures.Enabled(app.Configuration, "Flow"),
            growth = WorkbenchFeatures.Enabled(app.Configuration, "Growth"),
            office = WorkbenchFeatures.Enabled(app.Configuration, "Office"),
            pool = WorkbenchFeatures.Enabled(app.Configuration, "Pool"),
            team = WorkbenchFeatures.Enabled(app.Configuration, "Team"),
        });
        var playground = app.Feature("/api/playground", "WorkflowPlayground");
        var history = app.Feature("/api/history", "RunHistory");
        history.MapGet("/runs", (WorkflowRuns runs) => Results.Ok(runs.Recent()));
        history.MapGet("/runs/{id:guid}", Find);

        playground.MapGet("/samples", (WorkflowSamples catalog) =>
            Results.Ok(catalog.All.Select(sample => new { sample.Id, sample.Project, sample.Title, sample.Request })));
        playground.MapPost("/samples/{id}/runs", Start);
        playground.MapGet("/runs/{id:guid}", Find);
        playground.MapPost("/runs/{id:guid}/decision", Decide);
    }

    private static IResult Start(string id, WorkflowSamples catalog, WorkflowRuns runs)
    {
        var sample = catalog.Find(id);
        if (sample is null)
        {
            return Results.NotFound();
        }

        var run = runs.Start(sample);
        return run is null
            ? Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "No replay route is available.")
            : Results.Created($"/api/playground/runs/{run.Id}", run);
    }

    private static IResult Find(Guid id, WorkflowRuns runs)
    {
        var run = runs.Find(id);
        return run is null ? Results.NotFound() : Results.Ok(run);
    }

    private static IResult Decide(Guid id, Decision decision, WorkflowRuns runs)
    {
        if (string.IsNullOrWhiteSpace(decision.Gate) || decision.Approved is not { } approved)
        {
            return Results.BadRequest();
        }

        var (view, conflict) = runs.Decide(id, decision.Gate, approved);
        if (conflict)
        {
            return Results.Conflict();
        }

        return view is null ? Results.NotFound() : Results.Ok(view);
    }
}
