using TokyoWS.Core;

namespace TokyoWS.Api;

internal static class HomeDashboard
{
    public static void MapHomeDashboard(this WebApplication app)
    {
        app.Feature("/api/home", "Home").MapGet("", (WorkflowRuns runs) =>
        {
            var recent = runs.Recent();
            return Results.Ok(new
            {
                total = recent.Count,
                waiting = recent.Count(run => run.Report.State == RunState.AwaitingApproval),
                completed = recent.Count(run => run.Report.State == RunState.Passed),
                needsAttention = recent.Count(run => run.Report.State is RunState.Stopped or RunState.Rejected),
                recent = recent.Take(12).Select(run => new { run.Id, run.Title, run.Project, run.UpdatedAt, run.Report.State }),
            });
        });
    }
}
