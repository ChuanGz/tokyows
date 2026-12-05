using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Handoffs.Tests;

public sealed class QuestionTests
{
    [Fact]
    public async Task ImplementSplitsIntoBackendAndFrontendAndJoinsBeforeVerify()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine, ("frontend-engineer", "Are amounts strings or numbers?"));
        engine.Answer("frontend-engineer/answer", Answer(resolved: true));
        await engine.DrainAsync();

        var implement = (await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId))).Where(attempt => attempt.StageKey == "implement").ToList();
        Assert.Equal(["backend", "frontend"], implement.Select(attempt => attempt.Area).Order());
        Assert.Contains(implement, attempt => attempt.AgentLabel == "Aoi · React");
        Assert.Single(await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId)), attempt => attempt.StageKey == "verify");

        var question = Assert.Single(await engine.ReadAsync(session => engine.Get<IHandoffs>().QuestionsAsync(session, runId)));
        Assert.Equal(QuestionStatus.Answered, question.Status);
        Assert.Equal("Kai · .NET", question.FromLabel);
        Assert.Equal("Aoi · React", question.ToLabel);
        Assert.Empty(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
    }

    [Fact]
    public async Task AnUnsettledQuestionAlertsTheOperatorEarlyWithoutStoppingTheRun()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await ReachImplementAsync(engine, ("frontend-engineer", "Who rounds the total, the API or the UI?"));
        engine.Answer("frontend-engineer/answer", Answer(resolved: false, answer: "Not specified.", blocker: "The interface reference does not say who rounds."));
        await engine.DrainAsync();

        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.Equal(AlertKind.Conflict, alert.Kind);
        Assert.Equal(AlertStatus.Open, alert.Status);
        Assert.Contains("Kai · .NET", alert.Parties, StringComparison.Ordinal);
        Assert.Contains("who rounds", alert.Evidence, StringComparison.Ordinal);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, (await engine.RunAsync(runId)).State);
    }

    private static async Task<string> ReachImplementAsync(EngineHarness engine, (string ToRole, string Question) question)
    {
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design("backend", "frontend"));
        engine.Answer(Backend, Implementation("API returns the discount.", question));
        engine.Answer(Frontend, Implementation("Breakdown shows the discount."));
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var gate = (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(gate => gate.Status == GateStatus.Open);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
        return runId;
    }
}
