using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Permissions.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Engine.Modules.Triage.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal sealed class ResultApplier(
    IPermissions permissions,
    StageStore store,
    StageScheduler scheduler,
    IRuns runs,
    IUsage usage,
    IEvidence evidence,
    IHandoffs handoffs,
    IGates gates,
    IDecisions decisions,
    IEscalations escalations,
    ITriage triage,
    ISelection selection,
    IAgents agents,
    EngineOptions options,
    IEventBus events,
    TimeProvider clock)
{
    public async Task ApplyAsync(DbSession session, string attemptId, AttemptResult result, string? diff)
    {
        var attempt = await store.GetAttemptAsync(session, attemptId);
        if (attempt is null || attempt.State is not (AttemptState.Running or AttemptState.Queued))
        {
            return;
        }

        if (result.Status == AttemptStatus.NeedsDecision && result.Decision is null)
        {
            result = result with { Status = AttemptStatus.Errored, Summary = $"The Agent asked for a decision but did not describe it. {result.Summary}" };
        }

        var run = (await runs.GetAsync(session, attempt.RunId))!;
        await usage.RecordAsync(session, run.Id, attempt.Id, attempt.StageKey, attempt.AgentLabel, result.Usage);

        var items = result.Evidence.ToList();
        if (!string.IsNullOrWhiteSpace(diff))
        {
            items.Add(new EvidenceItem("diff", $"Change in the working copy ({attempt.Area ?? attempt.StageName})", diff, attempt.AgentLabel));
        }

        await evidence.AddAsync(session, run.Id, attempt.Id, attempt.StageKey, items);
        var stageForReport = scheduler.FlowFor(run).Stage(attempt.StageKey);
        await StageReports.AddIfApplicableAsync(session, run, stageForReport, attempt, result, items, clock.GetUtcNow());
        await store.FinishAsync(session, attempt.Id, StateOf(result.Status), result.Summary, result);
        var outcome = await selection.RecordOutcomeAsync(session, attempt.Id, attempt.StageKey, result);
        await events.PublishAsync(session, new AttemptFinished(run.Id, attempt.Id, attempt.StageKey, attempt.StageName, attempt.AgentLabel, attempt.Area, result.Status, result.Summary));

        foreach (var question in result.Questions)
        {
            await handoffs.AskAsync(session, new QuestionDraft(run.Id, attempt.Id, attempt.StageKey, attempt.AgentLabel, question.ToRoleKey, question.Question));
        }

        var waiting = new List<PermissionRecord>();
        foreach (var need in result.PermissionNeeds)
        {
            var request = await permissions.RequestAsync(session, new PermissionNeedDraft(run.Id, attempt.Id, attempt.RoleKey, attempt.AgentLabel, need.Kind, need.Value, need.Reason));
            if (request.Status == PermissionStatus.Pending)
            {
                waiting.Add(request);
            }
        }

        var currentRound = await StageStore.MaxRoundAsync(session, run.Id, attempt.StageKey);
        var acts = run.State == RunState.Running && run.StageKey == attempt.StageKey && attempt.Round == currentRound;
        if (!acts)
        {
            if (result.Findings.Count > 0)
            {
                await evidence.AddFindingsAsync(session, run.Id, attempt.Id, attempt.StageKey, result.Findings, "not-acted");
            }

            return;
        }

        var stage = scheduler.FlowFor(run).Stage(attempt.StageKey);
        if (await CheckBudgetExceededAsync(session, run, stage) is { } budgetReason)
        {
            await scheduler.BlockAsync(
                session,
                run.Id,
                stage,
                new AlertDraft(
                    run.Id,
                    $"budget:{run.Id}:{stage.Key}",
                    AlertKind.Blocker,
                    "Run budget limit reached",
                    Labels.WorkflowEngine,
                    run.WorkLabel,
                    stage.Key,
                    budgetReason,
                    "The run was paused automatically to prevent runaway token spend.",
                    "Review usage on the Run page, then raise the flow budget or resume/stop the run."),
                budgetReason);
            return;
        }

        switch (result.Status)
        {
            case AttemptStatus.Failed or AttemptStatus.Errored when waiting.Count > 0:
                await OnBlockingOutcomeAsync(session, run, stage, attempt, result with { Summary = $"{result.Summary} Waiting for the operator: {string.Join("; ", waiting.Select(request => $"{request.Kind} '{request.Value}'"))}." }, ExecutionOutcome.PermissionDenied);
                break;
            case not AttemptStatus.Completed and not AttemptStatus.NeedsDecision when outcome is ExecutionOutcome.PermissionDenied or ExecutionOutcome.NoModelAvailable:
                await OnBlockingOutcomeAsync(session, run, stage, attempt, result, outcome);
                break;
            case AttemptStatus.Errored when outcome is ExecutionOutcome.QuotaExceeded or ExecutionOutcome.ProviderUnavailable:

                await scheduler.QueueAttemptAsync(session, run.Id, stage, attempt.Round, attempt.Area, attempt.RoleKey, Triggers.Retry, $"{outcome}: trying another model. {result.Summary}");
                break;
            case AttemptStatus.Completed:
                await OnCompletedAsync(session, run, stage, attempt, result);
                break;
            case AttemptStatus.NeedsDecision:
                await OnDecisionNeededAsync(session, run, stage, attempt, result.Decision!);
                break;
            case AttemptStatus.Failed:
                await OnFailedAsync(session, run, stage, attempt, result);
                break;
            default:
                await OnErroredAsync(session, run, stage, attempt, result.Summary);
                break;
        }
    }

    public async Task CompleteStageAsync(DbSession session, RunRecord run, StageDefinition stage, int round)
    {
        var flow = scheduler.FlowFor(run);
        var outputs = (await StageStore.LatestPerAreaAsync(session, run.Id, stage.Key, round)).Where(attempt => attempt.Result is not null).ToList();
        var last = outputs[^1];
        var evidenceIds = (await evidence.ListAsync(session, run.Id)).Where(item => outputs.Any(output => output.Id == item.AttemptId)).Select(item => item.Id).ToList();
        var given = outputs.Where(output => output.Result!.Handoff is not null).Select(output => (output.AgentLabel, Handoff: output.Result!.Handoff!)).ToList();
        var summary = string.Join(" ", outputs.Select(output => output.Result!.Summary));

        if (stage.OutputKind == OutputKind.Analysis && last.Result!.RecommendedPath is { } recommended and not RoutePath.Standard)
        {
            var routeReason = last.Result.RouteReason ?? summary;
            if (recommended == RoutePath.BlockedEarly)
            {
                await scheduler.BlockAsync(
                    session,
                    run.Id,
                    stage,
                    new AlertDraft(
                        run.Id,
                        $"early-block:{run.Id}",
                        AlertKind.Blocker,
                        "Analyze blocked the ticket early",
                        last.AgentLabel,
                        run.WorkLabel,
                        stage.Key,
                        routeReason,
                        "The run stopped after Analyze because of a critical impact, blocker, or unresolved ambiguity.",
                        "Review the A-* report and resolve the blocker or clarify with team before resuming."),
                    routeReason);
                return;
            }

            if (recommended == RoutePath.EarlyExit)
            {
                await handoffs.RecordAsync(
                    session,
                    new HandoffDraft(
                        run.Id,
                        last.Id,
                        stage.Key,
                        "completion",
                        string.Join(" + ", outputs.Select(output => output.AgentLabel).Distinct()),
                        options.OperatorLabel,
                        "Confirm early exit after Analyze.",
                        routeReason,
                        "Operator confirmation to close the run early.",
                        given.SelectMany(item => item.Handoff.OpenQuestions).ToList(),
                        evidenceIds));
                await gates.OpenAsync(session, run.Id, GateKeys.CompletionConfirmation, stage.Key, last.Id, $"Early exit: {routeReason}");
                await runs.ChangeStateAsync(session, run.Id, RunState.AwaitingCompletionConfirmation, stage.Key, stage.Number, $"Early exit recommended after Analyze ({routeReason}). Waiting for team to confirm.", Labels.WorkflowEngine);
                return;
            }

            if (recommended == RoutePath.TestOnly
                && flow.Stages.FirstOrDefault(candidate => candidate.OutputKind == OutputKind.Verification) is { } verifyStage)
            {
                await handoffs.RecordAsync(
                    session,
                    new HandoffDraft(
                        run.Id,
                        last.Id,
                        stage.Key,
                        verifyStage.Key,
                        string.Join(" + ", outputs.Select(output => output.AgentLabel).Distinct()),
                        StageScheduler.OwnerLabel(verifyStage, await agents.PinnedAsync(session, run.TeamVersion)),
                        given.Count == 0 ? verifyStage.Goal : string.Join("\n", given.Select(item => item.Handoff.Goal).Distinct()),
                        $"Test-only short path: {routeReason}",
                        given.Count == 0 ? verifyStage.ExpectedOutput : string.Join("\n", given.Select(item => item.Handoff.ExpectedOutput).Distinct()),
                        given.SelectMany(item => item.Handoff.OpenQuestions).ToList(),
                        evidenceIds));
                await scheduler.EnterStageAsync(session, run.Id, verifyStage, Triggers.Advance, $"Analyze routed directly to {verifyStage.Name} (test-only short path): {routeReason}");
                return;
            }
        }

        var next = flow.Next(stage.Key);

        await handoffs.RecordAsync(
            session,
            new HandoffDraft(
                run.Id,
                last.Id,
                stage.Key,
                next?.Key ?? "completion",
                string.Join(" + ", outputs.Select(output => output.AgentLabel).Distinct()),
                next is null ? options.OperatorLabel : StageScheduler.OwnerLabel(next, await agents.PinnedAsync(session, run.TeamVersion)),
                given.Count == 0 ? next?.Goal ?? "Confirm completion." : string.Join("\n", given.Select(item => item.Handoff.Goal).Distinct()),
                given.Count == 0 ? string.Join("\n", outputs.Select(output => $"{output.AgentLabel}: {output.Result!.Summary}")) : string.Join("\n", given.Select(item => $"{item.AgentLabel}: {item.Handoff.Context}")),
                given.Count == 0 ? next?.ExpectedOutput ?? "A completion decision." : string.Join("\n", given.Select(item => item.Handoff.ExpectedOutput).Distinct()),
                given.SelectMany(item => item.Handoff.OpenQuestions).ToList(),
                evidenceIds));

        if (stage.GateAfter is not null)
        {
            await gates.OpenAsync(session, run.Id, stage.GateAfter, stage.Key, last.Id, summary);
            await runs.ChangeStateAsync(session, run.Id, RunState.AwaitingApproval, stage.Key, stage.Number, $"Waiting for the operator to approve {stage.Name}.", Labels.WorkflowEngine);
            return;
        }

        if (next is null)
        {
            await gates.OpenAsync(session, run.Id, GateKeys.CompletionConfirmation, stage.Key, last.Id, summary);
            await runs.ChangeStateAsync(session, run.Id, RunState.AwaitingCompletionConfirmation, stage.Key, stage.Number, "Ready for completion. Waiting for the operator to confirm.", Labels.WorkflowEngine);
            return;
        }

        await scheduler.EnterStageAsync(session, run.Id, next, Triggers.Advance, $"{stage.Name} handed off to {next.Name}.");
    }

    private async Task OnCompletedAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt, AttemptResult result)
    {
        var judgesWork = stage.OutputKind is OutputKind.Verification or OutputKind.Review;
        var blocking = judgesWork ? BlockingFindings(stage, result) : [];
        var noted = result.Findings.Where(finding => !judgesWork || !finding.Blocking).ToList();
        if (noted.Count > 0)
        {
            await evidence.AddFindingsAsync(session, run.Id, attempt.Id, stage.Key, noted, "noted");
        }

        if (blocking.Count > 0)
        {
            var reworks = await StageStore.CountReworksAsync(session, run.Id);
            var route = triage.RouteFindings(new FindingCase(stage, scheduler.FlowFor(run), blocking, reworks));
            var reworking = route.Kind == RouteKind.ReworkUpstream && route.TargetStage is not null;
            await evidence.AddFindingsAsync(session, run.Id, attempt.Id, stage.Key, blocking, reworking ? $"rework:{route.TargetStage}" : "blocked");
            var findingsText = string.Join("; ", blocking.Select(finding => finding.Text));
            if (reworking)
            {
                await scheduler.ReworkAsync(session, run, stage, route.TargetStage!, $"{stage.Name} found blocking problems: {findingsText}", attempt.AgentLabel);
            }
            else
            {
                await scheduler.BlockAsync(
                    session,
                    run.Id,
                    stage,
                    new AlertDraft(run.Id, $"findings:{run.Id}", AlertKind.Blocker, $"{stage.Name} findings cannot be routed back automatically", attempt.AgentLabel, run.WorkLabel, route.TargetStage, findingsText, "The run is stopped.", $"{route.Reason} Review the findings and resume the run with direction."),
                    route.Reason);
            }

            return;
        }

        if (stage.HasAssignments)
        {
            var latest = await StageStore.LatestPerAreaAsync(session, run.Id, stage.Key, attempt.Round);
            if (latest.Any(other => other.State != AttemptState.Completed))
            {
                return;
            }
        }

        await CompleteStageAsync(session, run, stage, attempt.Round);
    }

    private async Task OnDecisionNeededAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt, DecisionRequest decision)
    {
        var area = attempt.Area is null ? string.Empty : $" ({attempt.Area})";
        await decisions.RequestAsync(session, new DecisionDraft(run.Id, attempt.Id, stage.Key, stage.Number, decision, $"{stage.Label}{area}: {stage.Goal}", attempt.AgentLabel));
        await runs.ChangeStateAsync(session, run.Id, RunState.AwaitingDecision, stage.Key, stage.Number, $"Waiting for the operator to decide: {decision.Question}", Labels.WorkflowEngine);
    }

    private async Task OnFailedAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt, AttemptResult result)
    {
        var goal = await escalations.RecordFailureAsync(session, run.Id, stage.Key, attempt.GoalKey, attempt.Id, result);
        var reworks = await StageStore.CountReworksAsync(session, run.Id);
        var route = triage.RouteFailure(new FailureCase(stage, scheduler.FlowFor(run), result.Diagnosis, goal, reworks));
        switch (route.Kind)
        {
            case RouteKind.Retry when await IsStuckLoopAsync(session, scheduler.FlowFor(run), attempt):
                await scheduler.BlockAsync(
                    session,
                    run.Id,
                    stage,
                    new AlertDraft(
                        run.Id,
                        $"stuck:{attempt.GoalKey}",
                        AlertKind.Blocker,
                        $"Stuck loop detected in {stage.Name}",
                        attempt.AgentLabel,
                        run.WorkLabel,
                        stage.Key,
                        $"Identical failure repeated: {result.Diagnosis?.Cause ?? result.Summary}",
                        "Stopped early to avoid burning tokens on identical retries.",
                        "Review the repeated failure and give direction or adjust the task before resuming."),
                    $"Stuck loop detected after repeated identical failure: {result.Diagnosis?.Cause ?? result.Summary}");
                break;
            case RouteKind.Retry:
                await scheduler.QueueAttemptAsync(session, run.Id, stage, attempt.Round, attempt.Area, attempt.RoleKey, Triggers.Retry, $"{route.Reason} Last attempt: {result.Summary}");
                break;
            case RouteKind.RequestGuidance:
                var area = attempt.Area is null ? string.Empty : $" (your part: {attempt.Area})";
                await escalations.RequestGuidanceAsync(
                    session,
                    new GuidanceDraft(
                        run.Id,
                        stage.Key,
                        attempt.GoalKey,
                        attempt.Id,
                        attempt.AgentLabel,
                        attempt.RoleKey,
                        stage.Number,
                        stage.Name,
                        stage.Goal + area,
                        stage.Purpose,
                        result.UnresolvedQuestion ?? result.Summary,
                        result.RequestType ?? (result.Proposal is null ? RequestType.Ideas : RequestType.ProposalDecision),
                        result.Proposal,
                        result.Trace,
                        result.Diagnosis,
                        route.GuidanceTrigger ?? GuidanceTriggers.FailureThreshold));
                break;
            case RouteKind.ReworkUpstream:
                await scheduler.ReworkAsync(session, run, stage, route.TargetStage!, $"{attempt.AgentLabel} traced the failure to {route.TargetStage}: {result.Diagnosis?.Cause ?? result.Summary}", attempt.AgentLabel);
                break;
            default:
                await scheduler.BlockAsync(
                    session,
                    run.Id,
                    stage,
                    new AlertDraft(
                        run.Id,
                        $"goal:{attempt.GoalKey}",
                        AlertKind.Blocker,
                        $"{attempt.AgentLabel} cannot reach the {stage.Name} goal",
                        attempt.AgentLabel,
                        run.WorkLabel,
                        result.Diagnosis?.RootStageKey,
                        $"{result.Summary} Diagnosis: {Prose.Sentence(result.Diagnosis?.Cause ?? "unknown")}",
                        "The run is stopped.",
                        $"{route.Reason} Give direction and resume, or cancel the run."),
                    route.Reason);
                break;
        }
    }

    private async Task OnBlockingOutcomeAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt, AttemptResult result, ExecutionOutcome outcome)
    {
        var permission = outcome == ExecutionOutcome.PermissionDenied;
        await scheduler.BlockAsync(
            session,
            run.Id,
            stage,
            new AlertDraft(
                run.Id,
                $"{(permission ? "permission" : "no-model")}:{attempt.GoalKey}",
                AlertKind.Execution,
                permission ? $"{attempt.AgentLabel} was denied a permission it needs" : $"No model can run {attempt.AgentLabel}",
                attempt.AgentLabel,
                run.WorkLabel,
                null,
                result.Summary,
                permission
                    ? "The run is stopped. Retrying or a stronger model would hit the same refusal, and the engine does not widen access or hand the work to a more privileged Agent."
                    : "The run is stopped. Every model in the role's tier range is out of quota, disabled, or unavailable.",
                permission
                    ? "Grant or reject the pending permission request on the Run page, then resume. Every grant and revocation is recorded."
                    : "Add or enable a model in the Pool for this tier range, widen the role's range on the Team screen, or resume after the quota resets."),
            permission ? "Permission denied." : "No model available.");
    }

    private async Task OnErroredAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt, string error)
    {
        var errors = await StageStore.CountInGoalAsync(session, attempt.GoalKey, AttemptState.Errored);
        var route = triage.RouteError(errors, options.ErrorRetries, error);
        if (route.Kind == RouteKind.Retry)
        {
            await scheduler.QueueAttemptAsync(session, run.Id, stage, attempt.Round, attempt.Area, attempt.RoleKey, Triggers.Retry, route.Reason);
            return;
        }

        var agent = (await agents.PinnedAsync(session, run.TeamVersion)).FindByRole(attempt.RoleKey);
        await scheduler.BlockAsync(
            session,
            run.Id,
            stage,
            new AlertDraft(
                run.Id,
                $"execution:{attempt.GoalKey}",
                AlertKind.Execution,
                $"{attempt.AgentLabel} could not run",
                $"{attempt.AgentLabel} ({agent?.Provider ?? "unknown provider"} {agent?.Model})",
                run.WorkLabel,
                null,
                error,
                "The run is stopped. This is a provider, tool, or workspace failure, not a goal failure.",
                "Fix the provider, tool, or workspace problem, then resume the run."),
            route.Reason);
    }

    private static List<Finding> BlockingFindings(StageDefinition stage, AttemptResult result)
    {
        var blocking = result.Findings.Where(finding => finding.Blocking).ToList();
        foreach (var failed in result.CriterionResults.Where(criterion => !criterion.Passed))
        {
            if (!blocking.Any(finding => string.Equals(finding.Criterion, failed.Criterion, StringComparison.OrdinalIgnoreCase)))
            {
                blocking.Add(new Finding($"Criterion not met: {Prose.Sentence(failed.Criterion)} {failed.Evidence}", "high", true, null, failed.Criterion));
            }
        }

        if (stage.OutputKind == OutputKind.Review && result.ReadyForCompletion == false && blocking.Count == 0)
        {
            blocking.Add(new Finding($"The reviewer does not recommend completion: {result.Summary}", "high", true, null, null));
        }

        return blocking;
    }

    private async Task<string?> CheckBudgetExceededAsync(DbSession session, RunRecord run, StageDefinition stage)
    {
        var limits = scheduler.FlowFor(run).Limits;
        if (limits.MaxTokensPerRun is null && limits.MaxTokensPerStage is null && limits.MaxCostUsdPerRun is null)
        {
            return null;
        }

        var summary = await usage.SummarizeAsync(session, run.Id);
        var runTokens = summary.Total.InputTokens + summary.Total.OutputTokens;
        if (limits.MaxTokensPerRun is { } maxRunTokens && runTokens >= maxRunTokens)
        {
            return $"Run token budget exceeded: {runTokens:N0} / {maxRunTokens:N0} tokens.";
        }

        if (limits.MaxCostUsdPerRun is { } maxCost && summary.Total.CostUsd is { } cost && cost >= maxCost)
        {
            return $"Run cost budget exceeded: ${cost:0.####} / ${maxCost:0.####}.";
        }

        if (limits.MaxTokensPerStage is { } maxStageTokens)
        {
            var stageGroup = summary.ByStage.FirstOrDefault(group => string.Equals(group.Key, stage.Key, StringComparison.Ordinal));
            var stageTokens = stageGroup is null ? 0 : stageGroup.Totals.InputTokens + stageGroup.Totals.OutputTokens;
            if (stageTokens >= maxStageTokens)
            {
                return $"Stage '{stage.Name}' token budget exceeded: {stageTokens:N0} / {maxStageTokens:N0} tokens.";
            }
        }

        return null;
    }

    private static async Task<bool> IsStuckLoopAsync(DbSession session, FlowDefinition flow, AttemptRecord attempt)
    {
        if (flow.Limits.StuckFailureThreshold is not { } threshold || threshold < 2)
        {
            return false;
        }

        var failed = (await StageStore.ForGoalAsync(session, attempt.GoalKey))
            .Where(item => item.State == AttemptState.Failed && item.Result is not null)
            .TakeLast(threshold)
            .ToList();
        if (failed.Count < threshold)
        {
            return false;
        }

        static string Signature(AttemptRecord item) =>
            (item.Result!.Diagnosis?.Cause ?? item.Result.Summary).Trim();

        var first = Signature(failed[0]);
        return !string.IsNullOrEmpty(first) && failed.All(item => string.Equals(Signature(item), first, StringComparison.OrdinalIgnoreCase));
    }

    private static AttemptState StateOf(AttemptStatus status) => status switch
    {
        AttemptStatus.Completed => AttemptState.Completed,
        AttemptStatus.Failed => AttemptState.Failed,
        AttemptStatus.NeedsDecision => AttemptState.NeedsDecision,
        _ => AttemptState.Errored,
    };
}
