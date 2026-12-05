using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Assignments.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal sealed class StageScheduler(StageStore store, IRuns runs, IAlerts alerts, IAssignments assignments, IFlows flows, IAgents agents, IJobScheduler jobs, IEventBus events)
{
    public const string AttemptJobKind = "attempt";

    public FlowDefinition FlowFor(RunRecord run) => flows.ForVersion(run.FlowVersion);

    public async Task<FlowDefinition> FlowAsync(DbSession session, string runId) =>
        FlowFor(await runs.GetAsync(session, runId) ?? throw new InvalidOperationException($"Run '{runId}' was not found."));

    public async Task<TeamVersion> TeamAsync(DbSession session, string runId)
    {
        var run = await runs.GetAsync(session, runId) ?? throw new InvalidOperationException($"Run '{runId}' was not found.");
        return await agents.PinnedAsync(session, run.TeamVersion);
    }

    public static string OwnerLabel(StageDefinition stage, TeamVersion team)
    {
        var roles = stage.OwnerRole is not null ? [stage.OwnerRole] : stage.Assignments.Values.Distinct().ToList();
        return string.Join(" + ", roles.Select(team.LabelFor));
    }

    public async Task EnterStageAsync(DbSession session, string runId, StageDefinition stage, string trigger, string reason)
    {
        var round = await StageStore.MaxRoundAsync(session, runId, stage.Key) + 1;
        await store.AddEntryAsync(session, runId, stage.Key, round, trigger, reason);
        await runs.ChangeStateAsync(session, runId, RunState.Running, stage.Key, stage.Number, reason, Labels.WorkflowEngine);
        await events.PublishAsync(session, new StageEntered(runId, stage.Key, stage.Number, stage.Name, round, trigger, reason));

        var note = trigger is Triggers.Start or Triggers.Advance ? null : reason;
        if (!stage.HasAssignments)
        {
            await QueueAttemptAsync(session, runId, stage, round, null, stage.OwnerRole!, trigger, note);
            return;
        }

        var areas = await DesignedAreasAsync(session, runId);
        var plan = assignments.Plan(stage, areas);
        if (plan.Assignments.Count == 0)
        {
            var run = (await runs.GetAsync(session, runId))!;
            await BlockAsync(
                session,
                runId,
                stage,
                new AlertDraft(
                    runId,
                    $"no-assignment:{runId}:{stage.Key}",
                    AlertKind.Conflict,
                    $"Design named no area that {stage.Name} can assign",
                    $"{Labels.WorkflowEngine} → {OwnerLabel(FlowFor(run).Stage(DesignStageKey(FlowFor(run))), await TeamAsync(session, runId))}",
                    run.WorkLabel,
                    DesignStageKey(FlowFor(run)),
                    $"Affected areas from Design: {(areas.Count == 0 ? "none" : string.Join(", ", areas))}. Assignable areas: {string.Join(", ", stage.Assignments.Keys)}.",
                    $"{stage.Name} cannot start.",
                    "Reject the design with the affected areas it should name, or correct the flow's assignments."),
                $"{stage.Name} has no assignable area.");
            return;
        }

        foreach (var assignment in plan.Assignments)
        {
            await QueueAttemptAsync(session, runId, stage, round, assignment.Area, assignment.RoleKey, trigger, note);
        }
    }

    public async Task<string?> QueueAttemptAsync(DbSession session, string runId, StageDefinition stage, int round, string? area, string roleKey, string trigger, string? note)
    {
        var agent = (await TeamAsync(session, runId)).FindByRole(roleKey);
        if (agent is null)
        {
            var run = (await runs.GetAsync(session, runId))!;
            await BlockAsync(
                session,
                runId,
                stage,
                new AlertDraft(runId, $"unstaffed:{roleKey}", AlertKind.Execution, $"No Agent is configured for role '{roleKey}'", Labels.WorkflowEngine, run.WorkLabel, null, $"{stage.Label} needs role '{roleKey}'.", "The run cannot continue.", "Add the role on the Team screen, then resume the run. The run keeps its pinned team, so a new run may be needed."),
                $"No Agent for role '{roleKey}'.");
            return null;
        }

        var attemptId = await store.AddAttemptAsync(session, runId, stage.Key, stage.Number, stage.Name, round, area, roleKey, agent.Label, trigger, note);
        await jobs.EnqueueAsync(session, runId, AttemptJobKind, attemptId);
        await events.PublishAsync(session, new AttemptQueued(runId, attemptId, stage.Key, stage.Number, stage.Name, agent.Label, area, trigger));
        return attemptId;
    }

    public async Task ReworkAsync(DbSession session, RunRecord run, StageDefinition fromStage, string targetKey, string reason, string raisedBy)
    {
        var flow = FlowFor(run);
        var target = flow.Stage(targetKey);
        var count = await alerts.CountUpstreamCauseAsync(session, run.Id, run.WorkItem.Reference.Key, targetKey, flow.Limits.UpstreamAlertThreshold);
        await events.PublishAsync(session, new ReworkRequested(run.Id, fromStage.Key, targetKey, reason, count.Count, raisedBy));
        if (count.ThresholdReached)
        {
            await alerts.RaiseAsync(
                session,
                new AlertDraft(
                    run.Id,
                    $"upstream:{run.Id}:{targetKey}",
                    AlertKind.UpstreamRework,
                    $"{target.Name} output has caused rework {count.Count} times",
                    $"{OwnerLabel(target, await agents.PinnedAsync(session, run.TeamVersion))} → {raisedBy}",
                    run.WorkLabel,
                    targetKey,
                    reason,
                    $"{fromStage.Name} keeps failing because of {target.Name}. Each loop repeats {target.Name} and every stage after it.",
                    $"Check the {target.Name} output and give its owner direction, or correct it before the next loop."));
        }

        await store.DiscardQueuedAsync(session, run.Id);
        await EnterStageAsync(session, run.Id, target, Triggers.Rework, reason);
    }

    public async Task BlockAsync(DbSession session, string runId, StageDefinition stage, AlertDraft alert, string reason)
    {
        await alerts.RaiseAsync(session, alert);
        await store.DiscardQueuedAsync(session, runId);
        await runs.ChangeStateAsync(session, runId, RunState.Blocked, stage.Key, stage.Number, reason, Labels.WorkflowEngine);
    }

    public async Task ContinueStageAsync(DbSession session, RunRecord run, string trigger, string note)
    {
        var flow = FlowFor(run);
        var stage = run.StageKey is null ? flow.First : flow.Stage(run.StageKey);
        var round = await StageStore.MaxRoundAsync(session, run.Id, stage.Key);
        if (round == 0)
        {
            await EnterStageAsync(session, run.Id, stage, trigger, note);
            return;
        }

        var latest = await StageStore.LatestPerAreaAsync(session, run.Id, stage.Key, round);
        var unfinished = latest.Where(attempt => attempt.State is AttemptState.Failed or AttemptState.Errored or AttemptState.NeedsDecision or AttemptState.Discarded).ToList();
        if (unfinished.Count == 0 && latest.All(attempt => attempt.State == AttemptState.Completed))
        {
            await EnterStageAsync(session, run.Id, stage, trigger, note);
            return;
        }

        await runs.ChangeStateAsync(session, run.Id, RunState.Running, stage.Key, stage.Number, note, Labels.WorkflowEngine);
        foreach (var attempt in unfinished)
        {
            await QueueAttemptAsync(session, run.Id, stage, round, attempt.Area, attempt.RoleKey, trigger, note);
        }
    }

    private static string DesignStageKey(FlowDefinition flow) => flow.Stages.FirstOrDefault(stage => stage.OutputKind == OutputKind.Design)?.Key ?? flow.First.Key;

    private async Task<IReadOnlyList<string>> DesignedAreasAsync(DbSession session, string runId)
    {
        var design = await StageStore.LatestCompletedOutputAsync(session, runId, DesignStageKey(await FlowAsync(session, runId)));
        return design.SelectMany(attempt => attempt.Result!.AffectedAreas).ToList();
    }
}
