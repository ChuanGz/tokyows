using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Knowledge.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class TokenOptimizationTests
{
    [Fact]
    public void FilterDiffOmitsLockfilesAndGeneratedFilesWhileKeepingSourceDiffs()
    {
        var diff = """
            diff --git a/src/Pricing.cs b/src/Pricing.cs
            --- a/src/Pricing.cs
            +++ b/src/Pricing.cs
            @@ -1,2 +1,3 @@
            +var discount = 0.05m;
            diff --git a/pnpm-lock.yaml b/pnpm-lock.yaml
            --- a/pnpm-lock.yaml
            +++ b/pnpm-lock.yaml
            @@ -1,500 +1,500 @@
            +huge-lockfile-noise
            diff --git a/Forms/Main.Designer.cs b/Forms/Main.Designer.cs
            --- a/Forms/Main.Designer.cs
            +++ b/Forms/Main.Designer.cs
            +generated-designer-noise
            """;

        var filtered = ContextCompactor.FilterDiff(diff);

        Assert.Contains("var discount = 0.05m;", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain("huge-lockfile-noise", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain("generated-designer-noise", filtered, StringComparison.Ordinal);
        Assert.Contains("Omitted 2 lockfile/generated diff(s)", filtered, StringComparison.Ordinal);
    }

    [Fact]
    public void TrimLogOutputKeepsErrorLinesAndTailForLongLogs()
    {
        var lines = Enumerable.Range(1, 100)
            .Select(i => i == 25 ? "src/Order.cs(12,5): error CS1002: ; expected" : $"info line {i}")
            .ToList();

        var trimmed = ContextCompactor.TrimLogOutput(string.Join("\n", lines), maxLines: 20);

        Assert.Contains("Trimmed 100 log lines", trimmed, StringComparison.Ordinal);
        Assert.Contains("error CS1002", trimmed, StringComparison.Ordinal);
        Assert.Contains("info line 100", trimmed, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatKnowledgeBoundsTotalLengthForTokenBudget()
    {
        var hits = Enumerable.Range(1, 20)
            .Select(i => new KnowledgeHit("kb", $"Doc {i}", new string('x', 600), null, null))
            .ToList();

        var formatted = ContextCompactor.FormatKnowledge(new KnowledgeSearch("pricing", hits, []), maxLength: 1_000);

        Assert.Contains("remaining knowledge hits omitted", formatted, StringComparison.Ordinal);
        Assert.True(formatted.Length <= 1_200);
    }

    [Fact]
    public async Task RunBlocksAutomaticallyWhenTokenBudgetIsExceeded()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var flows = engine.Get<IFlows>();
        var active = flows.Active;
        var budgeted = active with { Limits = active.Limits with { MaxTokensPerRun = 500 } };
        var staffed = new HashSet<string>(StringComparer.Ordinal) { RoleKeys.Analyst, RoleKeys.Architect, RoleKeys.BackendEngineer, RoleKeys.FrontendEngineer, RoleKeys.Verifier, RoleKeys.Reviewer };
        var activated = await flows.ActivateAsync(new ActivateFlowCommand("req_budget", 1, budgeted, "Add run token budget"), staffed, CancellationToken.None);
        Assert.True(activated.Succeeded);

        engine.Answer(Analyst, Analysis());

        var runId = await engine.StartAsync();
        await using (var session = await engine.Get<Database>().BeginAsync(CancellationToken.None))
        {
            await engine.Get<IUsage>().RecordAsync(
                session,
                runId,
                null,
                "analyze",
                "Ren · Analyst",
                [new UsageRecord("call_1", "claude", "claude-opus-5-5", "high", 400, 200, 0, 0, 100, 0.01m, UsageProvenance.Reported)]);
            await session.CommitAsync();
        }

        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.StartsWith("budget:", alert.CauseKey, StringComparison.Ordinal);
        Assert.Contains("token budget exceeded", alert.Evidence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StuckLoopDetectorStopsEarlyAfterIdenticalConsecutiveFailures()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var flows = engine.Get<IFlows>();
        var active = flows.Active;
        var guarded = active with { Limits = active.Limits with { StuckFailureThreshold = 2 } };
        var staffed = new HashSet<string>(StringComparer.Ordinal) { RoleKeys.Analyst, RoleKeys.Architect, RoleKeys.BackendEngineer, RoleKeys.FrontendEngineer, RoleKeys.Verifier, RoleKeys.Reviewer };
        var activated = await flows.ActivateAsync(new ActivateFlowCommand("req_stuck", 1, guarded, "Enable stuck loop detector"), staffed, CancellationToken.None);
        Assert.True(activated.Succeeded);

        engine.Answer(Analyst, Failed(), Failed(), Analysis());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.StartsWith("stuck:", alert.CauseKey, StringComparison.Ordinal);
    }
}
