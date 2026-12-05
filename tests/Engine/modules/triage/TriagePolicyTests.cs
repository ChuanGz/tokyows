using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Triage.Contract;
using TokyoWS.Engine.Modules.Triage.Domain;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Triage.Tests;

public sealed class TriagePolicyTests
{
    private static readonly FlowDefinition Flow = new(
        "sdlc",
        "SDLC",
        string.Empty,
        "v1",
        [
            Stage(1, "analyze", OutputKind.Analysis),
            Stage(2, "design", OutputKind.Design, "analyze"),
            Stage(3, "implement", OutputKind.Implementation, "analyze", "design"),
            Stage(4, "verify", OutputKind.Verification, "analyze", "design", "implement"),
        ],
        new FlowLimits(FailuresBeforeGuidance: 3, AttemptsAfterGuidance: 1, MaxReworksPerRun: 4, UpstreamAlertThreshold: 2));

    private readonly TriagePolicy triage = new();

    [Fact]
    public void AnUpstreamCauseGoesBackUpstreamNotToTheTeamLead()
    {
        var route = triage.RouteFailure(Failure("implement", Known("design"), failures: 3));

        Assert.Equal(RouteKind.ReworkUpstream, route.Kind);
        Assert.Equal("design", route.TargetStage);
    }

    [Fact]
    public void AnUpstreamCauseBlocksOnceTheReworkLimitIsReached()
    {
        var route = triage.RouteFailure(Failure("implement", Known("design"), failures: 1, reworks: 4));

        Assert.Equal(RouteKind.BlockAndAlert, route.Kind);
    }

    [Fact]
    public void ARootStageThatIsNotAnAllowedReworkTargetStaysInTheStage()
    {
        var route = triage.RouteFailure(Failure("design", Known("implement"), failures: 1));

        Assert.Equal(RouteKind.Retry, route.Kind);
    }

    [Fact]
    public void AnAgentWithoutADiagnosisAsksTheTeamLeadAtOnce()
    {
        var route = triage.RouteFailure(Failure("implement", new Diagnosis(false, null, null, null, "Everything"), failures: 1));

        Assert.Equal(RouteKind.RequestGuidance, route.Kind);
        Assert.Equal(GuidanceTriggers.NoDiagnosis, route.GuidanceTrigger);
    }

    [Theory]
    [InlineData(1, RouteKind.Retry)]
    [InlineData(2, RouteKind.Retry)]
    [InlineData(3, RouteKind.RequestGuidance)]
    public void ADiagnosedFailureRetriesUntilTheGuidanceThreshold(int failures, RouteKind expected)
    {
        Assert.Equal(expected, triage.RouteFailure(Failure("implement", Known(null), failures)).Kind);
    }

    [Fact]
    public void AFailureAfterGuidanceBlocksAndAlertsTheOperator()
    {
        var route = triage.RouteFailure(Failure("implement", Known(null), failures: 4, sinceGuidance: 1, guidanceGiven: true));

        Assert.Equal(RouteKind.BlockAndAlert, route.Kind);
    }

    [Fact]
    public void FindingsGoToTheEarliestStageThatCausedThem()
    {
        var route = triage.RouteFindings(new FindingCase(
            Flow.Stage("verify"),
            Flow,
            [new Finding("Wrong rounding", "high", true, "implement", null), new Finding("Criterion contradicts the work item", "high", true, "analyze", null)],
            0));

        Assert.Equal(RouteKind.ReworkUpstream, route.Kind);
        Assert.Equal("analyze", route.TargetStage);
    }

    [Fact]
    public void FindingsWithoutARootStageGoBackToImplement()
    {
        var route = triage.RouteFindings(new FindingCase(Flow.Stage("verify"), Flow, [new Finding("Test fails", "high", true, null, null)], 0));

        Assert.Equal("implement", route.TargetStage);
    }

    [Theory]
    [InlineData(1, RouteKind.Retry)]
    [InlineData(2, RouteKind.Retry)]
    [InlineData(3, RouteKind.BlockAndAlert)]
    public void ExecutionErrorsRetryThenBlock(int errors, RouteKind expected)
    {
        Assert.Equal(expected, triage.RouteError(errors, allowedRetries: 2, "CLI not found").Kind);
    }

    private static FailureCase Failure(string stage, Diagnosis diagnosis, int failures, int sinceGuidance = 0, bool guidanceGiven = false, int reworks = 0) =>
        new(Flow.Stage(stage), Flow, diagnosis, new GoalStatus(failures, guidanceGiven ? sinceGuidance : failures, guidanceGiven, false), reworks);

    private static Diagnosis Known(string? rootStage) => new(true, "Rounding order", rootStage, "The rounding step", null);

    private static StageDefinition Stage(int number, string key, OutputKind kind, params string[] reworkTargets) =>
        new(number, key, key, "owner", new Dictionary<string, string>(), kind, "goal", "purpose", "output", false, null, reworkTargets);
}
