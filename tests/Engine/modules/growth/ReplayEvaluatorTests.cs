using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Growth.Domain;

namespace TokyoWS.Engine.Modules.Growth.Tests;

public sealed class ReplayEvaluatorTests
{
    [Fact]
    public void MarksCandidateBetterWhenCasesImproveWithZeroRegressions()
    {
        var summary = ReplayEvaluator.Summarize([
            new ReplayCaseResult("run_1", "PROJ-1", false, true, 2, 0, -1200),
            new ReplayCaseResult("run_2", "PROJ-2", true, true, 1, 1, -300),
        ]);

        Assert.Equal("better", summary.Verdict);
        Assert.Equal(1, summary.Improved);
        Assert.Equal(0, summary.Regressed);
        Assert.Equal(0.5, summary.PassRateBefore);
        Assert.Equal(1.0, summary.PassRateAfter);
        Assert.Equal(-1500, summary.NetTokenDelta);
    }

    [Fact]
    public void MarksCandidateWorseIfAnyHeldOutCaseRegresses()
    {
        var summary = ReplayEvaluator.Summarize([
            new ReplayCaseResult("run_1", "PROJ-1", false, true, 2, 0, -500),
            new ReplayCaseResult("run_2", "PROJ-2", true, false, 0, 1, 400),
        ]);

        Assert.Equal("worse", summary.Verdict);
        Assert.Equal(1, summary.Regressed);
    }
}
