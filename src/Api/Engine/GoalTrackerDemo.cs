using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Runtime.Modules.Providers.Adapters.Scripted;

namespace TokyoWS.Api.Engine;

internal static class GoalTrackerDemo
{
    public const string ScenarioResource = "DemoScenarios.goal-tracker-sprint.json";

    private const string Source = "local";
    private const string RequestPrefix = "goal-tracker-demo";
    private const string EvaluationKey = "team-lead/evaluation";
    private const string DefaultApproval = "Approved for the Goal Tracker demo.";
    private const int MaxSteps = 150;

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var scenario = DemoScenario.Load(ScenarioResource);
        var script = services.GetRequiredService<ScriptedResponses>();
        var existing = await ReadRunsAsync(services, cancellationToken);
        if (existing.Count > 0)
        {
            RestoreLiveReplies(scenario, existing, script);
            return;
        }

        var jobs = services.GetRequiredService<JobProcessor>();
        await jobs.RecoverAsync(cancellationToken);
        foreach (var demoRun in scenario.Runs.Where(candidate => !candidate.StaysOpen))
        {
            Enqueue(script, demoRun.Replies);
            await DriveAsync(services, jobs, demoRun, cancellationToken);
        }

        await ProposeAsync(services, jobs, script, scenario.Proposals, cancellationToken);

        foreach (var demoRun in scenario.Runs.Where(candidate => candidate.StaysOpen))
        {
            Enqueue(script, demoRun.Replies);
            Enqueue(script, demoRun.LiveReplies ?? []);
            await DriveAsync(services, jobs, demoRun, cancellationToken);
        }
    }

    private static void RestoreLiveReplies(DemoScenario scenario, IReadOnlyList<RunRecord> existing, ScriptedResponses script)
    {
        foreach (var demoRun in scenario.Runs.Where(candidate => candidate.LiveReplies is { Count: > 0 }))
        {
            var open = existing.Any(run => run.WorkItem.Reference.Key == demoRun.WorkKey && !RunStates.IsFinal(run.State));
            if (open)
            {
                Enqueue(script, demoRun.LiveReplies!);
            }
        }
    }

    private static void Enqueue(ScriptedResponses script, IReadOnlyList<DemoReply> replies)
    {
        foreach (var reply in replies)
        {
            script.Enqueue(reply.Key, reply.Reply.GetRawText());
        }
    }

    private static async Task DriveAsync(IServiceProvider services, JobProcessor jobs, DemoRun demoRun, CancellationToken cancellationToken)
    {
        var controls = services.GetRequiredService<IControls>();
        var started = await controls.StartRunAsync(new StartRunCommand(Source, demoRun.WorkKey, $"{RequestPrefix}:{demoRun.WorkKey}:start"), cancellationToken);
        if (!started.Succeeded || started.RunId is not { } runId)
        {
            throw new InvalidOperationException($"Could not start the {demoRun.WorkKey} demo run: {started.Message}");
        }

        var actor = new Operator(controls, demoRun.WorkKey);
        var gates = new Queue<DemoGate>(demoRun.Operator.Gates ?? []);
        var decisions = new Queue<DemoDecision>(demoRun.Operator.Decisions ?? []);
        for (var step = 0; step < MaxSteps; step++)
        {
            var state = await ReadAsync(services, runId, cancellationToken);
            if (state.Run.State == RunState.Done)
            {
                await FollowUpAsync(services, jobs, actor, demoRun, runId, cancellationToken);
                return;
            }

            if (state.Gate is { } gate)
            {
                if (gates.Count == 0 && demoRun.Operator.StopAtGate == gate.GateKey)
                {
                    return;
                }

                var action = gates.Count > 0 ? gates.Dequeue() : new DemoGate(gate.GateKey, true, DefaultApproval);
                if (action.Gate != gate.GateKey)
                {
                    throw new InvalidOperationException($"The {demoRun.WorkKey} demo expected the {action.Gate} gate but {gate.GateKey} opened.");
                }

                await actor.ApplyAsync(state.Run, action.Approve ? ControlActions.Approve : ControlActions.Reject, gate.Id, note: action.Note, cancellationToken: cancellationToken);
            }
            else if (state.Decision is { } decision)
            {
                var choice = decisions.Count > 0 ? decisions.Dequeue() : new DemoDecision(decision.Recommendation, null);
                await actor.ApplyAsync(state.Run, ControlActions.Decide, decision.Id, choice.Choice, choice.Note, cancellationToken);
            }
            else if (!await jobs.ProcessNextAsync(cancellationToken))
            {
                throw new InvalidOperationException($"The {demoRun.WorkKey} demo stopped in {state.Run.State}: {state.Run.StateReason}");
            }
        }

        throw new InvalidOperationException($"The {demoRun.WorkKey} demo did not complete within {MaxSteps} steps.");
    }

    private static async Task FollowUpAsync(IServiceProvider services, JobProcessor jobs, Operator actor, DemoRun demoRun, string runId, CancellationToken cancellationToken)
    {
        await DrainAsync(jobs, cancellationToken);

        var state = await ReadAsync(services, runId, cancellationToken);
        foreach (var (guidance, feedback) in state.Guidance.Where(item => item.Status == GuidanceStatus.Answered).Zip(demoRun.Operator.AdviceFeedback ?? []))
        {
            state = await ReadAsync(services, runId, cancellationToken);
            await actor.ApplyAsync(state.Run, ControlActions.AdviceFeedback, guidance.Id, feedback.Verdict, feedback.Note, cancellationToken);
        }

        foreach (var (alert, resolution) in state.OpenAlerts.Zip(demoRun.Operator.Alerts ?? []))
        {
            state = await ReadAsync(services, runId, cancellationToken);
            await actor.ApplyAsync(state.Run, ControlActions.ResolveAlert, alert.Id, note: resolution.Note, cancellationToken: cancellationToken);
        }
    }

    private static async Task ProposeAsync(IServiceProvider services, JobProcessor jobs, ScriptedResponses script, IReadOnlyList<DemoProposal> proposals, CancellationToken cancellationToken)
    {
        var growth = services.GetRequiredService<IGrowth>();
        foreach (var proposal in proposals)
        {
            if (proposal.TargetKind != GrowthTargets.Skill)
            {
                throw new InvalidOperationException($"The demo can only propose skill changes, not '{proposal.TargetKind}'.");
            }

            var current = await CurrentSkillAsync(services, proposal.TargetId, cancellationToken);
            var request = $"{RequestPrefix}:proposal:{proposal.TargetId}";
            var created = Require(await growth.CreateAsync(
                new CreateProposalCommand($"{request}:create", proposal.TargetKind, proposal.TargetId, proposal.Title, proposal.Evidence, new ProposalChange(Instructions: $"{current.TrimEnd()}\n{proposal.Append}\n"), proposal.Signal),
                cancellationToken));

            script.Enqueue(EvaluationKey, proposal.Evaluation.GetRawText());
            Require(await growth.EvaluateAsync(created.Id, new ProposalActionCommand($"{request}:evaluate", created.Revision), cancellationToken));
            await DrainAsync(jobs, cancellationToken);

            if (proposal.Advance != "activate")
            {
                continue;
            }

            var evaluated = await ProposalAsync(services, created.Id, cancellationToken);
            var approved = Require(await growth.ApproveAsync(created.Id, new ProposalActionCommand($"{request}:approve", evaluated.Revision, proposal.Note), cancellationToken));
            Require(await growth.ActivateAsync(created.Id, new ProposalActionCommand($"{request}:activate", approved.Revision, proposal.Note), cancellationToken));
        }
    }

    private static async Task DrainAsync(JobProcessor jobs, CancellationToken cancellationToken)
    {
        var more = true;
        while (more)
        {
            more = await jobs.ProcessNextAsync(cancellationToken);
        }
    }

    private static T Require<T>(TokyoWS.Engine.Kernel.VersionResult<T> result)
        where T : class =>
        result is { Succeeded: true, Value: { } value }
            ? value
            : throw new InvalidOperationException($"The Goal Tracker demo could not update Growth: {result.Message} {string.Join(" ", result.Problems)}");

    private static async Task<string> CurrentSkillAsync(IServiceProvider services, string skillId, CancellationToken cancellationToken)
    {
        await using var session = await services.GetRequiredService<Database>().ReadAsync(cancellationToken);
        var skill = (await services.GetRequiredService<ISkills>().CurrentAsync(session)).FirstOrDefault(candidate => candidate.SkillId == skillId)
            ?? throw new InvalidOperationException($"The demo proposal targets the unknown skill '{skillId}'.");
        return skill.Instructions;
    }

    private static async Task<ProposalRecord> ProposalAsync(IServiceProvider services, string proposalId, CancellationToken cancellationToken)
    {
        await using var session = await services.GetRequiredService<Database>().ReadAsync(cancellationToken);
        return (await services.GetRequiredService<IGrowth>().ListAsync(session)).First(candidate => candidate.Id == proposalId);
    }

    private static async Task<IReadOnlyList<RunRecord>> ReadRunsAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var session = await services.GetRequiredService<Database>().ReadAsync(cancellationToken);
        return await services.GetRequiredService<IRuns>().ListAsync(session, new RunFilter(Limit: 100));
    }

    private static async Task<DemoState> ReadAsync(IServiceProvider services, string runId, CancellationToken cancellationToken)
    {
        await using var session = await services.GetRequiredService<Database>().ReadAsync(cancellationToken);
        var run = await services.GetRequiredService<IRuns>().GetAsync(session, runId)
            ?? throw new InvalidOperationException("The Goal Tracker demo run was not found.");
        var gates = await services.GetRequiredService<IGates>().ForRunAsync(session, runId);
        var decisions = await services.GetRequiredService<IDecisions>().ForRunAsync(session, runId);
        var guidance = await services.GetRequiredService<IEscalations>().ForRunAsync(session, runId);
        var alerts = await services.GetRequiredService<IAlerts>().ForRunAsync(session, runId);
        return new DemoState(
            run,
            gates.SingleOrDefault(candidate => candidate.Status == GateStatus.Open),
            decisions.FirstOrDefault(candidate => candidate.Status == DecisionStatus.Pending),
            guidance,
            alerts.Where(candidate => candidate.Status == AlertStatus.Open).ToList());
    }

    private sealed record DemoState(RunRecord Run, GateRecord? Gate, DecisionRecord? Decision, IReadOnlyList<GuidanceRecord> Guidance, IReadOnlyList<AlertRecord> OpenAlerts);

    private sealed class Operator(IControls controls, string workKey)
    {
        private int requests;

        public async Task ApplyAsync(RunRecord run, string action, string targetId, string? choice = null, string? note = null, CancellationToken cancellationToken = default)
        {
            var result = await controls.ApplyAsync(
                run.Id,
                new RunControlCommand(action, run.Revision, $"{RequestPrefix}:{workKey}:{++requests}", targetId, choice, note),
                cancellationToken);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"The {workKey} demo could not {action}: {result.Message}");
            }
        }
    }
}
