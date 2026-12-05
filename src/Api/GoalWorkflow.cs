using TokyoWS.Core;

namespace TokyoWS.Api;

internal static class GoalWorkflow
{
    private const string Flag = "Features:GoalWorkflow";
    private const string DisabledType = "urn:tokyows:feature-disabled";

    public static void MapGoalWorkflow(this WebApplication app, GoalSamples samples, IConfiguration configuration)
    {
        bool Enabled() => bool.TryParse(configuration[Flag], out var enabled) && enabled;

        app.MapGet("/api/features", () => new { goalWorkflow = Enabled() });
        app.MapGet("/api/goals", () => Enabled() ? Results.Ok(samples.All) : Disabled());
        app.MapPost("/api/goals/{id}/run", (string id) =>
        {
            if (!Enabled())
            {
                return Disabled();
            }

            var goal = samples.Find(id);
            return goal is null ? Results.NotFound() : Results.Ok(BuildFlow(goal).Run());
        });
    }

    private static IResult Disabled() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        type: DisabledType,
        title: "Goal checks are disabled.");

    private static Flow BuildFlow(Goal goal) => new([
        new FlowStep("plan", "Check the plan", () => goal.Milestones.Length >= 2
            ? new StepResult(true, "The goal has at least two milestones.")
            : new StepResult(false, "Add at least two milestones.")),
        new FlowStep("progress", "Check progress", () => Array.Exists(goal.Milestones, item => item.Complete)
            ? new StepResult(true, "At least one milestone is complete.")
            : new StepResult(false, "Complete the first milestone before reviewing progress.")),
        new FlowStep("next", "Find the next step", () =>
        {
            var next = Array.Find(goal.Milestones, item => !item.Complete);
            return new StepResult(true, next is null
                ? "All milestones are complete."
                : $"Next milestone: {next.Title}.");
        }),
    ]);
}
