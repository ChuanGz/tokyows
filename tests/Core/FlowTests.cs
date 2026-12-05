using TokyoWS.Core;
using Xunit;

namespace TokyoWS.Tests;

public sealed class FlowTests
{
    [Fact]
    public void ReportsStepsInTheirDeclaredOrder()
    {
        FlowStep[] steps = [Pass("analysis"), Pass("plan")];
        var flow = new Flow(steps);
        steps[0] = Pass("changed");

        var report = flow.Run();

        Assert.True(report.Passed);
        Assert.Collection(
            report.Steps,
            step => Assert.Equal("analysis", step.Key),
            step => Assert.Equal("plan", step.Key));
    }

    [Fact]
    public void StopsAndExplainsTheFirstFailure()
    {
        var flow = new Flow([
            Pass("analysis"),
            new FlowStep("verification", "Verification", StepKind.Verification, () => new StepResult(false, "The expected result was missing.")),
            new FlowStep("feedback", "Feedback", StepKind.Feedback, () => throw new InvalidOperationException("Later step ran.")),
        ]);

        var report = flow.Run();

        Assert.Equal(RunState.Stopped, report.State);
        Assert.Collection(
            report.Steps,
            step => Assert.True(step.Result.Passed),
            step => Assert.Equal("The expected result was missing.", step.Result.Detail));
    }

    [Fact]
    public void RejectsMissingAndDuplicateStepDefinitions()
    {
        Assert.Throws<ArgumentException>(() => new Flow([]));
        Assert.Throws<ArgumentException>(() => new Flow([Pass(" ")]));
        Assert.Throws<ArgumentException>(() => new Flow([Pass("plan"), Pass("plan")]));
    }

    [Fact]
    public void RejectsImplementationBeforeAnEarlierApprovalGate()
    {
        var implementation = Pass("implementation", StepKind.Implementation);
        Assert.Throws<ArgumentException>(() => new Flow([implementation, Pass("plan") with { ApprovalAfter = true }]));
    }

    [Fact]
    public void ApprovalResumesAfterThePlanWithoutRepeatingIt()
    {
        var plans = 0;
        var implementations = 0;
        var flow = new Flow([
            Pass("analysis"),
            new FlowStep("plan", "Plan", StepKind.Plan, () => new StepResult(true, (++plans).ToString(System.Globalization.CultureInfo.InvariantCulture)), ApprovalAfter: true),
            new FlowStep("implementation", "Implementation", StepKind.Implementation, () => new StepResult(true, (++implementations).ToString(System.Globalization.CultureInfo.InvariantCulture))),
        ]);

        var run = flow.Start();
        var pending = run.Report;

        Assert.Equal(RunState.AwaitingApproval, pending.State);
        Assert.Equal("plan", pending.Gate);
        Assert.Equal(0, implementations);
        Assert.Equal(RunState.Passed, run.Decide(true).State);
        Assert.Null(run.Report.Gate);
        Assert.Equal(1, plans);
        Assert.Equal(1, implementations);
        Assert.Equal(2, pending.Steps.Count);
        Assert.Throws<InvalidOperationException>(() => run.Decide(true));
    }

    [Fact]
    public void RejectionLeavesImplementationUnrun()
    {
        var flow = new Flow([
            Pass("plan", StepKind.Plan) with { ApprovalAfter = true },
            new FlowStep("implementation", "Implementation", StepKind.Implementation, () => throw new InvalidOperationException("Implementation ran.")),
        ]);

        var report = flow.Start().Decide(false);

        Assert.Equal(RunState.Rejected, report.State);
        Assert.Null(report.Gate);
        Assert.Equal("plan", Assert.Single(report.Steps).Key);
    }

    private static FlowStep Pass(string key, StepKind kind = StepKind.Analysis) =>
        new(key, key, kind, () => new StepResult(true, "Ready."));
}
