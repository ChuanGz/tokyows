using System.Text.Json;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.StandIn.Contract;
using TokyoWS.Engine.Modules.StandIn.Domain;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.StandIn.Tests;

public sealed class StandInTests
{
    private static readonly string[] SourcesFixture = ["ADR-007"];

    private const string StandInKey = "operator/stand-in";

    private static string Reply(string direction, string? choice = null, bool needsOperator = false, string confidence = "high") =>
        JsonSerializer.Serialize(new
        {
            direction,
            choice,
            rationale = "Per the pricing rules.",
            sources = SourcesFixture,
            confidence,
            needsOperator,
            operatorQuestion = needsOperator ? "It changes a business rule." : null,
        });

    [Fact]
    public async Task TheStandInDecidesADecisionAndTheAgentContinuesWithItsChoice()
    {
        await using var engine = await EngineHarness.CreateAsync(standIn: true);
        engine.Answer(Analyst, NeedsDecision(), Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(StandInKey, Reply("Exclude promoted items, as ADR-007 says.", "Exclude promoted items"));
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var decision = Assert.Single(await engine.ReadAsync(session => engine.Get<IDecisions>().ForRunAsync(session, runId)));
        Assert.Equal(DecisionStatus.Decided, decision.Status);
        Assert.StartsWith("Operator stand-in", decision.DecidedBy, StringComparison.Ordinal);
        var answer = Assert.Single(await engine.ReadAsync(session => engine.Get<IStandIn>().ForRunAsync(session, runId)));
        Assert.Equal(StandInStatus.Applied, answer.Status);
        Assert.Equal(["ADR-007"], answer.Sources);
        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        Assert.Equal(Triggers.Decision, attempts.Last(attempt => attempt.StageKey == "analyze").Trigger);
    }

    [Fact]
    public async Task ADecisionThatNeedsOperatorReviewStaysPendingWithTheAdvice()
    {
        await using var engine = await EngineHarness.CreateAsync(standIn: true);
        engine.Answer(Analyst, NeedsDecision());
        engine.Answer(StandInKey, Reply("Probably exclude them.", "Exclude promoted items", needsOperator: true));
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        Assert.Equal(RunState.AwaitingDecision, (await engine.RunAsync(runId)).State);
        var answer = Assert.Single(await engine.ReadAsync(session => engine.Get<IStandIn>().ForRunAsync(session, runId)));
        Assert.Equal(StandInStatus.Advice, answer.Status);
        Assert.True(answer.NeedsOperator);
        Assert.StartsWith("Needs the operator:", answer.Outcome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlockedGoalIsResumedWithTheStandInsDirection()
    {
        await using var engine = await EngineHarness.CreateAsync(standIn: true);
        var runId = await ReachImplementAsync(engine);
        engine.Answer(Backend, Failed(), Failed(), Failed(), Failed(), Implementation());
        engine.Answer(TeamLead, Guidance());
        engine.Answer(StandInKey, Reply("Round once at the end in PriceCalculator.Total, not per line."));
        await engine.DrainAsync();

        var alerts = await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId));
        var goal = alerts.Single(alert => alert.CauseKey.StartsWith("goal:", StringComparison.Ordinal));
        Assert.Equal(AlertStatus.Resolved, goal.Status);
        Assert.StartsWith("Operator stand-in", goal.ResolvedBy, StringComparison.Ordinal);

        var execution = alerts.Single(alert => alert.Kind == AlertKind.Execution);
        Assert.Equal(AlertStatus.Open, execution.Status);
        var answers = await engine.ReadAsync(session => engine.Get<IStandIn>().ForRunAsync(session, runId));
        Assert.Equal([StandInStatus.Applied, StandInStatus.Advice], answers.Select(answer => answer.Status));
        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        var resumed = attempts.Last(attempt => attempt.StageKey == "implement");
        Assert.Equal(Triggers.Resume, resumed.Trigger);
        Assert.Contains("PriceCalculator.Total", resumed.Note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AlertKind.Execution, "permission:att_1", false)]
    [InlineData(AlertKind.Execution, "execution:att_1", false)]
    [InlineData(AlertKind.Blocker, "no-model:run_1", false)]
    [InlineData(AlertKind.Blocker, "budget:run_1:analyze", false)]
    [InlineData(AlertKind.Blocker, "stuck:goal_1", false)]
    [InlineData(AlertKind.Blocker, "goal:run_1:implement", true)]
    [InlineData(AlertKind.Blocker, "findings:run_1", true)]
    [InlineData(AlertKind.Conflict, "conflict:x", true)]
    public void OnlyAlertsThatAskForDirectionCanBeResumed(AlertKind kind, string causeKey, bool expected)
    {
        var alert = new AlertRecord("alt_1", "run_1", causeKey, kind, "t", "p", "w", null, "e", "i", "a", AlertStatus.Open, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null);
        Assert.Equal(expected, StandInDesk.NeedsDirection(alert));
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
