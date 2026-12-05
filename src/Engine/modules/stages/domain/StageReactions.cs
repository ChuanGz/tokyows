using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Store;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal sealed class StageReactions(StageScheduler scheduler, IRuns runs, IDecisions decisions, IAlerts alerts)
    : IEventListener<RunStarted>,
      IEventListener<GateDecided>,
      IEventListener<DecisionMade>,
      IEventListener<GuidanceAnswered>,
      IEventListener<RunResumeRequested>,
      IEventListener<ConflictUnresolved>
{
    public async Task HandleAsync(DbSession session, RunStarted engineEvent) =>
        await scheduler.EnterStageAsync(session, engineEvent.RunId, (await scheduler.FlowAsync(session, engineEvent.RunId)).First, Triggers.Start, $"Run started by {engineEvent.StartedBy}.");

    public async Task HandleAsync(DbSession session, GateDecided engineEvent)
    {
        var run = await runs.GetAsync(session, engineEvent.RunId);
        if (run is null || RunStates.IsFinal(run.State))
        {
            return;
        }

        var flow = scheduler.FlowFor(run);
        var stage = flow.Stage(engineEvent.StageKey);
        if (engineEvent.GateKey == GateKeys.CompletionConfirmation)
        {
            if (engineEvent.Approved)
            {
                await runs.ChangeStateAsync(session, run.Id, RunState.Done, stage.Key, stage.Number, "The operator confirmed completion.", engineEvent.ActorLabel);
            }
            else
            {
                var target = flow.Stage(engineEvent.ReworkTarget ?? DefaultRevisionTarget(run));
                await scheduler.EnterStageAsync(session, run.Id, target, Triggers.Revision, $"The operator did not confirm completion: {engineEvent.Reason}");
            }

            return;
        }

        if (!engineEvent.Approved)
        {
            var target = flow.Stage(engineEvent.ReworkTarget ?? stage.Key);
            await scheduler.EnterStageAsync(session, run.Id, target, Triggers.Revision, $"The operator asked for changes to {stage.Name}: {engineEvent.Reason}");
            return;
        }

        var next = flow.Next(stage.Key);
        if (next is null)
        {
            await runs.ChangeStateAsync(session, run.Id, RunState.AwaitingCompletionConfirmation, stage.Key, stage.Number, "Ready for completion. Waiting for the operator to confirm.", Labels.WorkflowEngine);
            return;
        }

        await scheduler.EnterStageAsync(session, run.Id, next, Triggers.Advance, $"The operator approved {stage.Name}.");
    }

    public async Task HandleAsync(DbSession session, DecisionMade engineEvent)
    {
        var run = await runs.GetAsync(session, engineEvent.RunId);
        if (run?.State != RunState.AwaitingDecision)
        {
            return;
        }

        var stillPending = (await decisions.ForRunAsync(session, run.Id)).Any(decision => decision.Status == DecisionStatus.Pending);
        if (!stillPending)
        {
            await scheduler.ContinueStageAsync(session, run, Triggers.Decision, $"The operator decided: {engineEvent.Choice}{(engineEvent.Note is null ? string.Empty : $" ({engineEvent.Note})")}. Continue with this decision.");
        }
    }

    public async Task HandleAsync(DbSession session, GuidanceAnswered engineEvent)
    {
        var run = await runs.GetAsync(session, engineEvent.RunId);
        var goalAttempts = await StageStore.ForGoalAsync(session, engineEvent.GoalKey);
        var attempt = goalAttempts.Count == 0 ? null : goalAttempts[^1];
        if (run is null || attempt is null || run.State != RunState.Running || run.StageKey != attempt.StageKey)
        {
            return;
        }

        var stage = scheduler.FlowFor(run).Stage(attempt.StageKey);
        if (!engineEvent.Available)
        {
            await scheduler.BlockAsync(
                session,
                run.Id,
                stage,
                new AlertDraft(
                    run.Id,
                    $"guidance:{engineEvent.GoalKey}",
                    AlertKind.Blocker,
                    $"{attempt.AgentLabel} needs guidance that the Team Lead could not give",
                    $"{attempt.AgentLabel} → {engineEvent.AdvisorLabel}",
                    run.WorkLabel,
                    null,
                    engineEvent.Rationale,
                    "The run is stopped.",
                    "Read the Agent's request in the run, give direction, and resume the run."),
                "The Team Lead could not give guidance.");
            return;
        }

        if (attempt.State is AttemptState.Queued or AttemptState.Running)
        {
            return;
        }

        await scheduler.QueueAttemptAsync(session, run.Id, stage, attempt.Round, attempt.Area, attempt.RoleKey, Triggers.Guidance, $"Apply the Team Lead's guidance. Recommended next step: {engineEvent.RecommendedNextStep}");
    }

    public async Task HandleAsync(DbSession session, RunResumeRequested engineEvent)
    {
        var run = await runs.GetAsync(session, engineEvent.RunId);
        if (run?.State == RunState.Blocked)
        {
            await scheduler.ContinueStageAsync(session, run, Triggers.Resume, $"The operator resumed the run: {engineEvent.Reason}");
        }
    }

    public async Task HandleAsync(DbSession session, ConflictUnresolved engineEvent)
    {
        var run = await runs.GetAsync(session, engineEvent.RunId);
        if (run is null || RunStates.IsFinal(run.State))
        {
            return;
        }

        await alerts.RaiseAsync(
            session,
            new AlertDraft(
                run.Id,
                $"conflict:{engineEvent.QuestionId}",
                AlertKind.Conflict,
                $"{engineEvent.FromLabel} and {engineEvent.ToLabel} could not settle a question",
                $"{engineEvent.FromLabel} ↔ {engineEvent.ToLabel}",
                run.WorkLabel,
                engineEvent.StageKey,
                $"Question: {engineEvent.Question}\nWhy it is open: {engineEvent.Blocker}",
                "Work continues on an assumption that may be wrong and cause rework later.",
                "Settle the question, or tell the owner which answer to use."));
    }

    private string DefaultRevisionTarget(RunRecord run) =>
        scheduler.FlowFor(run).Stages.FirstOrDefault(stage => stage.HasAssignments)?.Key ?? scheduler.FlowFor(run).First.Key;
}
