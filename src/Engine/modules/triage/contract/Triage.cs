using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Triage.Contract;

public enum RouteKind
{
    Retry,
    RequestGuidance,
    ReworkUpstream,
    BlockAndAlert,
}

public sealed record Route(RouteKind Kind, string Reason, string? TargetStage = null, string? GuidanceTrigger = null);

public sealed record FailureCase(StageDefinition Stage, FlowDefinition Flow, Diagnosis? Diagnosis, GoalStatus Goal, int ReworksSoFar);

public sealed record FindingCase(StageDefinition Stage, FlowDefinition Flow, IReadOnlyList<Finding> BlockingFindings, int ReworksSoFar);

public interface ITriage
{
    Route RouteFailure(FailureCase failure);

    Route RouteFindings(FindingCase findings);

    Route RouteError(int errorsForAttemptGoal, int allowedRetries, string reason);
}
