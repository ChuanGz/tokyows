using System.Text.Json;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class ShortPathTests
{
    private static readonly string[] CriteriaFixture = ["Verified against existing behavior."];

    private static string AnalysisWithRoute(string recommendedPath, string routeReason) =>
        JsonSerializer.Serialize(new
        {
            status = "completed",
            summary = routeReason,
            output = routeReason,
            handoff = new { goal = "Route per analysis", context = routeReason, expectedOutput = "Confirm or verify", openQuestions = Array.Empty<string>() },
            criteria = CriteriaFixture,
            affectedAreas = Array.Empty<string>(),
            interfaceReference = (string?)null,
            criterionResults = Array.Empty<object>(),
            findings = Array.Empty<object>(),
            readyForCompletion = (bool?)null,
            decision = (object?)null,
            trace = Array.Empty<object>(),
            diagnosis = (object?)null,
            requestType = (string?)null,
            unresolvedQuestion = (string?)null,
            proposal = (string?)null,
            questions = Array.Empty<object>(),
            evidence = new[] { new { kind = "kb", title = "Existing behavior", content = routeReason } },
            recommendedPath,
            routeReason,
        });

    [Fact]
    public async Task EarlyExitAfterAnalyzeWaitsForTeamConfirmationAndCompletesWithoutDesignOrImplement()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, AnalysisWithRoute("early_exit", "Already implemented in sprint 4.2; duplicate ticket."));

        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, run.State);
        Assert.Equal("analyze", run.StageKey);

        var gate = Assert.Single(await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId)));
        Assert.Equal(GateKeys.CompletionConfirmation, gate.GateKey);

        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
        Assert.Equal(RunState.Done, (await engine.RunAsync(runId)).State);

        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        Assert.Single(attempts);
        Assert.Equal("analyze", attempts[0].StageKey);
    }

    [Fact]
    public async Task TestOnlyShortPathSkipsDesignAndImplementAndEntersVerifyDirectly()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, AnalysisWithRoute("test_only", "Config-only change already deployed; verification only."));
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());

        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, run.State);

        var stages = (await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId)))
            .Select(attempt => attempt.StageKey)
            .ToList();
        Assert.Equal(["analyze", "verify", "feedback"], stages);
    }

    [Fact]
    public async Task BlockedEarlyAfterAnalyzeStopsRunWithEarlyBlockAlert()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, AnalysisWithRoute("blocked_early", "Conflicts with mandatory billing compliance rule."));

        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.StartsWith("early-block:", alert.CauseKey, StringComparison.Ordinal);
        Assert.Contains("billing compliance", alert.Evidence, StringComparison.OrdinalIgnoreCase);
    }
}
