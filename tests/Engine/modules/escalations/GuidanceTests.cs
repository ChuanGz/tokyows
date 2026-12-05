using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Escalations.Tests;

public sealed class GuidanceTests
{
    [Fact]
    public async Task AfterThreeFailuresTheAgentAsksTheTeamLeadWithItsTraceAndRetriesWithTheAdvice()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(), Failed(), Failed(), Implementation());
        engine.Answer(TeamLead, Guidance());
        await engine.DrainAsync();

        var guidance = Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        Assert.Equal(GuidanceTriggers.FailureThreshold, guidance.Trigger);
        Assert.Equal("Kai · .NET", guidance.RequesterLabel);
        Assert.Equal(3, guidance.StageNumber);
        Assert.Equal(RequestType.Ideas, guidance.RequestType);
        Assert.NotEmpty(guidance.Trace);
        Assert.Equal("Strategy pattern in PriceCalculator", guidance.Trace[0].Approach);
        Assert.True(guidance.Diagnosis!.Known);
        Assert.Equal(GuidanceStatus.Answered, guidance.Status);
        Assert.Equal("Team Lead", guidance.AdvisorLabel);

        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        var implement = attempts.Where(attempt => attempt.StageKey == "implement").ToList();
        Assert.Equal(4, implement.Count);
        Assert.Equal(Triggers.Guidance, implement[^1].Trigger);
        Assert.Equal(AttemptState.Completed, implement[^1].State);
    }

    [Fact]
    public async Task WhenGuidanceDoesNotHelpTheRunBlocksAndTheOperatorIsAlerted()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(), Failed(), Failed(), Failed());
        engine.Answer(TeamLead, Guidance());
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.Equal(AlertKind.Blocker, alert.Kind);
        Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
    }

    [Fact]
    public async Task AnAgentThatCannotDiagnoseItsFailureAsksImmediately()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(known: false), Implementation());
        engine.Answer(TeamLead, Guidance());
        await engine.DrainAsync();

        var guidance = Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        Assert.Equal(GuidanceTriggers.NoDiagnosis, guidance.Trigger);
        var implement = (await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId))).Where(attempt => attempt.StageKey == "implement").ToList();
        Assert.Equal(2, implement.Count);
    }

    [Fact]
    public async Task AFailureTracedToAnEarlierStageGoesBackThereInsteadOfToTheTeamLead()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(rootStage: "design"));
        await engine.DrainAsync();

        Assert.Empty(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        var run = await engine.RunAsync(runId);
        Assert.Equal("design", run.StageKey);
        Assert.Equal(RunState.AwaitingApproval, run.State);
    }

    [Fact]
    public async Task AProposalIsSentAsAProposalDecisionAndTheOperatorCanCorrectTheAdvice()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(known: false, proposal: "Round only once, after VAT."), Implementation());
        engine.Answer(TeamLead, Guidance());
        await engine.DrainAsync();

        var guidance = Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        Assert.Equal(RequestType.ProposalDecision, guidance.RequestType);
        Assert.Equal("Round only once, after VAT.", guidance.Proposal);

        Assert.False((await engine.ControlAsync(runId, ControlActions.AdviceFeedback, guidance.Id, choice: "corrected")).Succeeded);
        Assert.True((await engine.ControlAsync(runId, ControlActions.AdviceFeedback, guidance.Id, choice: "corrected", note: "Round per line, not per order.")).Succeeded);
        guidance = Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        Assert.Equal("corrected", guidance.FeedbackVerdict);
        Assert.Equal("Operator", guidance.FeedbackBy);
    }

    private static async Task<string> ReachImplementAsync(EngineHarness engine)
    {
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var gate = (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(gate => gate.Status == GateStatus.Open);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
        return runId;
    }
}
