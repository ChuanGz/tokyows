using System.Text.Json;
using System.Text.Json.Serialization;

namespace TokyoWS.Api;

internal sealed record Decision(string? Gate, bool? Approved);

internal static class WorkflowPlayground
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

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
            runs = WorkbenchFeatures.Enabled(app.Configuration, "Runs"),
            knowledge = WorkbenchFeatures.Enabled(app.Configuration, "Knowledge"),
            skills = WorkbenchFeatures.Enabled(app.Configuration, "Skills"),
            work = WorkbenchFeatures.Enabled(app.Configuration, "Work"),
            connect = WorkbenchFeatures.Enabled(app.Configuration, "Connect"),
            settings = WorkbenchFeatures.Enabled(app.Configuration, "Settings"),
        });
        var playground = app.Feature("/api/playground", "WorkflowPlayground");
        var history = app.Feature("/api/history", "RunHistory");
        history.MapGet("/runs", (WorkflowRuns runs) => Results.Json(runs.Recent(), Json));
        history.MapGet("/runs/{id:guid}", Find);

        playground.MapGet("/samples", (WorkflowSamples catalog) =>
            Results.Ok(catalog.All.Select(sample => new { sample.Id, sample.Project, sample.Title, sample.Request })));
        playground.MapPost("/samples/{id}/runs", Start);
        playground.MapGet("/runs/{id:guid}", Find);
        playground.MapPost("/runs/{id:guid}/decision", Decide);
    }

    private static IResult Start(string id, WorkflowSamples catalog, WorkflowRuns runs, HttpContext context)
    {
        var sample = catalog.Find(id);
        if (sample is null)
        {
            return Results.NotFound();
        }

        var run = runs.Start(sample);
        context.Response.Headers.Location = $"/api/playground/runs/{run.Id}";
        return Results.Json(run, Json, statusCode: StatusCodes.Status201Created);
    }

    private static IResult Find(Guid id, WorkflowRuns runs)
    {
        var run = runs.Find(id);
        return run is null ? Results.NotFound() : Results.Json(run, Json);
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

        return view is null ? Results.NotFound() : Results.Json(view, Json);
    }
}
