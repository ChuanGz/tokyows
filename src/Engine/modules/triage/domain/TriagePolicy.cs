using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Triage.Contract;

namespace TokyoWS.Engine.Modules.Triage.Domain;

internal sealed class TriagePolicy : ITriage
{
    public Route RouteFailure(FailureCase failure)
    {
        var limits = failure.Flow.Limits;
        var root = failure.Diagnosis?.RootStageKey;

        if (root is not null && IsAllowedUpstream(failure.Stage, failure.Flow, root))
        {
            return failure.ReworksSoFar >= limits.MaxReworksPerRun
                ? new Route(RouteKind.BlockAndAlert, $"The rework limit ({limits.MaxReworksPerRun}) is reached; the cause is in {Label(failure.Flow, root)}.")
                : new Route(RouteKind.ReworkUpstream, $"The Agent traced the failure to {Label(failure.Flow, root)}.", root);
        }

        if (failure.Goal.GuidanceGiven && failure.Goal.FailuresSinceGuidance >= Math.Max(1, limits.AttemptsAfterGuidance))
        {
            return new Route(RouteKind.BlockAndAlert, "The goal still failed after the Team Lead's guidance.");
        }

        if (failure.Diagnosis is not { Known: true } && !failure.Goal.GuidanceGiven)
        {
            return new Route(RouteKind.RequestGuidance, "The Agent could not diagnose the failure.", GuidanceTrigger: GuidanceTriggers.NoDiagnosis);
        }

        if (!failure.Goal.GuidanceGiven && failure.Goal.Failures >= limits.FailuresBeforeGuidance)
        {
            return new Route(RouteKind.RequestGuidance, $"Failure {failure.Goal.Failures} of {limits.FailuresBeforeGuidance} toward the same goal.", GuidanceTrigger: GuidanceTriggers.FailureThreshold);
        }

        return new Route(RouteKind.Retry, $"Failure {failure.Goal.Failures} of {limits.FailuresBeforeGuidance}; the Agent retries with its diagnosis.");
    }

    public Route RouteFindings(FindingCase findings)
    {
        var limits = findings.Flow.Limits;
        var allowed = findings.BlockingFindings
            .Select(finding => finding.RootStageKey ?? DefaultTarget(findings.Stage))
            .Where(target => target is not null && IsAllowedUpstream(findings.Stage, findings.Flow, target))
            .Select(target => target!)
            .ToList();

        var target = allowed.OrderBy(key => findings.Flow.Stages.ToList().FindIndex(stage => stage.Key == key)).FirstOrDefault()
            ?? DefaultTarget(findings.Stage);

        if (target is null)
        {
            return new Route(RouteKind.BlockAndAlert, "Blocking findings have no allowed rework target.");
        }

        return findings.ReworksSoFar >= limits.MaxReworksPerRun
            ? new Route(RouteKind.BlockAndAlert, $"The rework limit ({limits.MaxReworksPerRun}) is reached.")
            : new Route(RouteKind.ReworkUpstream, $"{findings.BlockingFindings.Count} blocking finding(s) trace to {Label(findings.Flow, target)}.", target);
    }

    public Route RouteError(int errorsForAttemptGoal, int allowedRetries, string reason) =>
        errorsForAttemptGoal > allowedRetries
            ? new Route(RouteKind.BlockAndAlert, $"The attempt could not run after {errorsForAttemptGoal} tries: {reason}")
            : new Route(RouteKind.Retry, $"The attempt could not run ({reason}); retrying.");

    private static bool IsAllowedUpstream(StageDefinition stage, FlowDefinition flow, string target) =>
        stage.ReworkTargets.Contains(target) && flow.IsBefore(target, stage.Key);

    private static string? DefaultTarget(StageDefinition stage) =>
    stage.ReworkTargets.Contains("implement") ? "implement" : (stage.ReworkTargets.Count == 0 ? null : stage.ReworkTargets[^1]);

    private static string Label(FlowDefinition flow, string key) => flow.Stage(key).Label;
}
