using TokyoWS.Core;
using Xunit;

namespace TokyoWS.Tests;

public sealed class FlowTests
{
    [Fact]
    public void ReportsStepsInTheirDeclaredOrder()
    {
        FlowStep[] steps = [Pass("plan"), Pass("progress")];
        var flow = new Flow(steps);
        steps[0] = Pass("changed");

        var report = flow.Run();

        Assert.True(report.Passed);
        Assert.Collection(
            report.Steps,
            step => Assert.Equal("plan", step.Key),
            step => Assert.Equal("progress", step.Key));
    }

    [Fact]
    public void StopsAndExplainsTheFirstFailure()
    {
        var flow = new Flow([
            Pass("plan"),
            new FlowStep("progress", "Progress", () => new StepResult(false, "Complete one milestone.")),
            new FlowStep("review", "Review", () => throw new InvalidOperationException("Later step ran.")),
        ]);

        var report = flow.Run();

        Assert.False(report.Passed);
        Assert.Collection(
            report.Steps,
            step => Assert.True(step.Result.Passed),
            step => Assert.Equal("Complete one milestone.", step.Result.Detail));
    }

    [Fact]
    public void RejectsMissingAndDuplicateStepDefinitions()
    {
        Assert.Throws<ArgumentException>(() => new Flow([]));
        Assert.Throws<ArgumentException>(() => new Flow([Pass(" ")]));
        Assert.Throws<ArgumentException>(() => new Flow([Pass("plan"), Pass("plan")]));
    }

    private static FlowStep Pass(string key) => new(key, key, () => new StepResult(true, "Ready."));
}
