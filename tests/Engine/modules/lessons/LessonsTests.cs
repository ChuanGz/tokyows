using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Engine.Modules.Timeline.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Lessons.Tests;

public sealed class LessonsTests
{
    [Fact]
    public async Task AnOperatorDecisionBecomesALessonThatTheNextRunsAnalystReads()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, NeedsDecision(), Analysis());
        var first = await engine.StartAsync();
        await engine.DrainAsync();
        var decision = Assert.Single(await engine.ReadAsync(session => engine.Get<IDecisions>().ForRunAsync(session, first)));
        Assert.True((await engine.ControlAsync(first, ControlActions.Decide, decision.Id, "Exclude promoted items", "No double discounts.")).Succeeded);
        await engine.DrainAsync();

        var lesson = Assert.Single(await engine.ReadAsync(session => engine.Get<ILessons>().ListAsync(session, 10)));
        Assert.Equal(LessonKinds.Decision, lesson.Kind);
        Assert.Equal("analyze", lesson.StageKey);
        Assert.Equal("Does the discount apply to promoted items?", lesson.Situation);
        Assert.Equal("Exclude promoted items", lesson.Lesson);
        Assert.Equal("No double discounts.", lesson.Reason);
        var timeline = await engine.ReadAsync(session => engine.Get<ITimeline>().ForRunAsync(session, first));
        Assert.Contains(timeline, entry => entry.Type == "lessons.recorded" && entry.Summary.Contains("Exclude promoted items", StringComparison.Ordinal));

        var ownContext = await ContextAsync(engine, first, "analyze");
        Assert.DoesNotContain(ownContext.Context, section => section.Title.StartsWith("Lessons the team recorded", StringComparison.Ordinal));
        var second = await engine.StartAsync("DEMO-2");
        var nextContext = await ContextAsync(engine, second, "analyze");
        var section = Assert.Single(nextContext.Context, candidate => candidate.Title == "Lessons the team recorded in earlier runs");
        Assert.Contains("Does the discount apply to promoted items? → Exclude promoted items (No double discounts.)", section.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectedGateAndCorrectedAdviceAreRecordedOncePerSource()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design(), Design());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        Assert.True((await engine.ControlAsync(runId, ControlActions.Reject, await OpenGateAsync(engine, runId), note: "Name the VAT rounding step.")).Succeeded);
        await engine.DrainAsync();
        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, await OpenGateAsync(engine, runId))).Succeeded);
        engine.Answer(Backend, Failed(known: false), Implementation());
        engine.Answer(TeamLead, Guidance());
        await engine.DrainAsync();

        var guidance = Assert.Single(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
        Assert.True((await engine.ControlAsync(runId, ControlActions.AdviceFeedback, guidance.Id, "confirmed")).Succeeded);
        Assert.True((await engine.ControlAsync(runId, ControlActions.AdviceFeedback, guidance.Id, "corrected", "Round once, after the discount and VAT.")).Succeeded);

        var lessons = await engine.ReadAsync(session => engine.Get<ILessons>().ForRunAsync(session, runId));
        Assert.Equal(2, lessons.Count);
        var change = Assert.Single(lessons, lesson => lesson.Kind == LessonKinds.ChangeRequest);
        Assert.Equal("design", change.StageKey);
        Assert.Equal("Name the VAT rounding step.", change.Lesson);
        var correction = Assert.Single(lessons, lesson => lesson.Kind == LessonKinds.Correction);
        Assert.Equal("Round once, after the discount and VAT.", correction.Lesson);
        Assert.Contains("Move rounding to the end of Calculate.", correction.Reason, StringComparison.Ordinal);
        Assert.Contains("Where should rounding happen?", correction.Situation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KnowledgeSearchFindsLessonsByEveryTerm()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, NeedsDecision(), Analysis());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var decision = Assert.Single(await engine.ReadAsync(session => engine.Get<IDecisions>().ForRunAsync(session, runId)));
        await engine.ControlAsync(runId, ControlActions.Decide, decision.Id, "Exclude promoted items");

        var source = engine.Get<IEnumerable<IKnowledgeSource>>().Single(candidate => candidate.Source == "Team lessons");
        var hit = Assert.Single((await source.SearchAsync("promoted EXCLUDE", 5, CancellationToken.None)).Value!);
        Assert.Contains("Exclude promoted items", hit.Excerpt, StringComparison.Ordinal);
        Assert.Empty((await source.SearchAsync("promoted rounding", 5, CancellationToken.None)).Value!);
    }

    private static async Task<string> OpenGateAsync(EngineHarness engine, string runId) =>
        (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(gate => gate.Status == GateStatus.Open).Id;

    private static Task<AttemptRequest> ContextAsync(EngineHarness engine, string runId, string stageKey) =>
        engine.ReadAsync(async session =>
        {
            var run = (await engine.Get<IRuns>().GetAsync(session, runId))!;
            var attempt = (await engine.Get<StageStore>().AttemptsAsync(session, runId)).Last(candidate => candidate.StageKey == stageKey);
            var stage = engine.Get<IFlows>().ForVersion(run.FlowVersion).Stages.Single(candidate => candidate.Key == stageKey);
            return await engine.Get<ContextAssembler>().BuildAsync(session, run, stage, attempt);
        });
}
