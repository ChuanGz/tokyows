using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Overview.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Decisions.Tests;

public sealed class DecisionTests
{
    [Fact]
    public async Task ABusinessQuestionPausesTheRunUntilTheOperatorDecidesAndTheAgentContinuesWithTheChoice()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, NeedsDecision(), Analysis());
        engine.Answer(Architect, Design());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        Assert.Equal(RunState.AwaitingDecision, (await engine.RunAsync(runId)).State);
        var decision = Assert.Single(await engine.ReadAsync(session => engine.Get<IDecisions>().ForRunAsync(session, runId)));
        Assert.Equal("Does the discount apply to promoted items?", decision.Question);
        Assert.Equal("Exclude promoted items", decision.Recommendation);
        Assert.Equal("Ren · Analyst", decision.RequestedBy);

        var overview = await engine.ReadAsync(session => engine.Get<IOverview>().GetAsync(session));
        var urgent = Assert.Single(overview.Urgent);
        Assert.Equal(UrgentKind.Decision, urgent.Kind);
        Assert.Equal(decision.Id, urgent.TargetId);

        Assert.False((await engine.ControlAsync(runId, ControlActions.Decide, decision.Id)).Succeeded);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Decide, decision.Id, choice: "Exclude promoted items")).Succeeded);
        await engine.DrainAsync();

        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        var resumed = attempts.Where(attempt => attempt.StageKey == "analyze").Last();
        Assert.Equal(Triggers.Decision, resumed.Trigger);
        Assert.Contains("Exclude promoted items", resumed.Note, StringComparison.Ordinal);
        Assert.Equal(RunState.AwaitingApproval, (await engine.RunAsync(runId)).State);
    }
}
