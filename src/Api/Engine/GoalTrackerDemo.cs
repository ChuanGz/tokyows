using TokyoWS.Api.Engine.Defaults;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Runtime.Modules.Providers.Adapters.Scripted;

namespace TokyoWS.Api.Engine;

internal static class GoalTrackerDemo
{
    private const int MaxSteps = 30;

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var script = services.GetRequiredService<ScriptedResponses>();
        foreach (var (key, reply) in GoalTrackerWorkspace.DemoReplies)
        {
            script.Enqueue(key, reply);
        }

        var controls = services.GetRequiredService<IControls>();
        var started = await controls.StartRunAsync(new StartRunCommand("local", "GOAL-1", "goal-tracker-demo:start"), cancellationToken);
        if (!started.Succeeded || started.RunId is not { } runId)
        {
            throw new InvalidOperationException($"Could not start the Goal Tracker demo: {started.Message}");
        }

        var jobs = services.GetRequiredService<JobProcessor>();
        await jobs.RecoverAsync(cancellationToken);
        for (var step = 0; step < MaxSteps; step++)
        {
            var (run, gate) = await ReadAsync(services, runId, cancellationToken);
            if (run.State == RunState.Done)
            {
                return;
            }

            if (gate is not null)
            {
                await ApproveAsync(controls, run, gate, cancellationToken);
            }
            else if (!await jobs.ProcessNextAsync(cancellationToken))
            {
                throw new InvalidOperationException($"The Goal Tracker demo stopped in {run.State}: {run.StateReason}");
            }
        }

        throw new InvalidOperationException("The Goal Tracker demo did not complete within the expected number of steps.");
    }

    private static async Task<(RunRecord Run, GateRecord? Gate)> ReadAsync(IServiceProvider services, string runId, CancellationToken cancellationToken)
    {
        var database = services.GetRequiredService<Database>();
        await using var session = await database.ReadAsync(cancellationToken);
        var run = await services.GetRequiredService<IRuns>().GetAsync(session, runId)
            ?? throw new InvalidOperationException("The Goal Tracker demo run was not found.");
        var gates = await services.GetRequiredService<IGates>().ForRunAsync(session, runId);
        return (run, gates.SingleOrDefault(candidate => candidate.Status == GateStatus.Open));
    }

    private static async Task ApproveAsync(IControls controls, RunRecord run, GateRecord gate, CancellationToken cancellationToken)
    {
        var approved = await controls.ApplyAsync(run.Id, new RunControlCommand(
            ControlActions.Approve, run.Revision, $"goal-tracker-demo:{gate.Id}", gate.Id, Note: "Approved for the scripted Goal Tracker example."), cancellationToken);
        if (!approved.Succeeded)
        {
            throw new InvalidOperationException($"Could not approve the Goal Tracker demo gate: {approved.Message}");
        }
    }
}
