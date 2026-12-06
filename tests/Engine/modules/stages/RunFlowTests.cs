using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Timeline.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class RunFlowTests
{
    [Fact]
    public async Task ARunGoesThroughEveryStageAndIsDoneOnlyAfterTheOperatorConfirms()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, Implementation());
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());

        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.AwaitingApproval, run.State);
        Assert.Equal("design", run.StageKey);

        var designGate = await OpenGateAsync(engine, runId);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, designGate.Id)).Succeeded);
        await engine.DrainAsync();

        run = await engine.RunAsync(runId);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, run.State);
        var completion = await OpenGateAsync(engine, runId);
        Assert.Equal(GateKeys.CompletionConfirmation, completion.GateKey);

        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, completion.Id)).Succeeded);
        run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Done, run.State);
        Assert.NotNull(run.CompletedAt);

        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        Assert.Equal(["analyze", "design", "implement", "verify", "feedback"], attempts.Select(attempt => attempt.StageKey));
        Assert.All(attempts, attempt => Assert.Equal(AttemptState.Completed, attempt.State));
        Assert.Equal("backend", attempts.Single(attempt => attempt.StageKey == "implement").Area);

        var handoffs = await engine.ReadAsync(session => engine.Get<IHandoffs>().ForRunAsync(session, runId));
        Assert.Equal(["design", "implement", "verify", "feedback", "completion"], handoffs.Select(handoff => handoff.ToStage));
        Assert.Equal("Ren · Analyst", handoffs[0].SenderLabel);
        Assert.Equal("Rei · Architect", handoffs[0].RecipientLabel);

        var evidence = await engine.ReadAsync(session => engine.Get<IEvidence>().ListAsync(session, runId));
        Assert.Contains(evidence, item => item.Kind == "diff" && item.StageKey == "implement");

        var usage = await engine.ReadAsync(session => engine.Get<IUsage>().SummarizeAsync(session, runId));
        Assert.Equal(5, usage.Total.Calls);
        Assert.Contains(usage.ByAgent, group => group.Key == "Kai · .NET");

        var timeline = await engine.ReadAsync(session => engine.Get<ITimeline>().ForRunAsync(session, runId));
        Assert.Contains(timeline, entry => entry.Actor == "Ren · Analyst" && entry.Summary.StartsWith("Completed Analyze", StringComparison.Ordinal));
        Assert.Contains(timeline, entry => entry.Actor == "Operator" && entry.Summary == "Approved completion confirmation.");
    }

    [Fact]
    public async Task RejectingTheDesignRerunsDesignWithTheReason()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design(), Design());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var gate = await OpenGateAsync(engine, runId);
        Assert.False((await engine.ControlAsync(runId, ControlActions.Reject, gate.Id)).Succeeded);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Reject, gate.Id, note: "Keep the cap configurable.")).Succeeded);
        await engine.DrainAsync();

        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        var rerun = attempts.Last(attempt => attempt.StageKey == "design");
        Assert.Equal(2, rerun.Round);
        Assert.Equal(Triggers.Revision, rerun.Trigger);
        Assert.Contains("Keep the cap configurable.", rerun.Note, StringComparison.Ordinal);
        Assert.Equal(RunState.AwaitingApproval, (await engine.RunAsync(runId)).State);
    }

    [Fact]
    public async Task AFindingCausedUpstreamGoesBackThereAndTheSecondTimeAlertsTheOperator()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, Implementation());
        engine.Answer(Verifier, BlockingFinding("analyze"), BlockingFinding("analyze"), Verified());
        engine.Answer(Reviewer, Reviewed());
        var runId = await engine.StartAsync();

        await DrainThroughDesignGateAsync(engine, runId);
        var alerts = await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId));
        Assert.Empty(alerts);
        var run = await engine.RunAsync(runId);
        Assert.Equal("design", run.StageKey);

        var findings = await engine.ReadAsync(session => engine.Get<IEvidence>().FindingsAsync(session, runId));
        Assert.Contains(findings, finding => finding.Disposition == "rework:analyze");

        await DrainThroughDesignGateAsync(engine, runId);
        alerts = await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId));
        var alert = Assert.Single(alerts);
        Assert.Equal(AlertKind.UpstreamRework, alert.Kind);
        Assert.Equal("analyze", alert.RootStage);
        Assert.Contains("Ren · Analyst", alert.Parties, StringComparison.Ordinal);

        await DrainThroughDesignGateAsync(engine, runId);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, (await engine.RunAsync(runId)).State);
    }

    [Fact]
    public async Task AnAttemptThatCannotRunIsRetriedThenBlocksWithAnExecutionAlert()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var runId = await engine.StartAsync();
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId));
        Assert.Equal(3, attempts.Count);
        Assert.All(attempts, attempt => Assert.Equal(AttemptState.Errored, attempt.State));
        var alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.Equal(AlertKind.Execution, alert.Kind);

        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        Assert.True((await engine.ControlAsync(runId, ControlActions.Resume, note: "Provider fixed.")).Succeeded);
        await engine.DrainAsync();

        Assert.Equal(RunState.AwaitingApproval, (await engine.RunAsync(runId)).State);
        alert = Assert.Single(await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId)));
        Assert.Equal(AlertStatus.Resolved, alert.Status);
    }

    [Fact]
    public async Task JobsInterruptedByARestartRunAgain()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        var runId = await engine.StartAsync();

        await using (var session = await engine.Get<Database>().BeginAsync())
        {
            await session.ExecuteAsync("UPDATE jobs SET status = 'running', tries = 1");
            await session.ExecuteAsync("UPDATE stage_attempts SET state = 'Running'");
            await session.CommitAsync();
        }

        await engine.Get<JobProcessor>().RecoverAsync(CancellationToken.None);
        await engine.DrainAsync();

        Assert.Equal(RunState.AwaitingApproval, (await engine.RunAsync(runId)).State);
    }

    [Fact]
    public async Task NotificationsGoToTheChannelOnlyWhenOneIsConfigured()
    {
        await using var quiet = await EngineHarness.CreateAsync();
        quiet.Answer(Analyst, Analysis());
        quiet.Answer(Architect, Design());
        await quiet.StartAsync();
        await quiet.DrainAsync();
        Assert.Empty(quiet.Notifier.Sent);

        await using var engine = await EngineHarness.CreateAsync(notificationChannel: "room-1");
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        await engine.StartAsync();
        await engine.DrainAsync();
        var notice = Assert.Single(engine.Notifier.Sent);
        Assert.Equal("room-1", notice.Channel);
        Assert.Contains("approve design", notice.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInterruptedAttemptHandsItsUnfinishedChangesToTheRetry()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, "not json", Implementation());
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());
        var workspace = (FakeWorkspace)engine.Get<Connectors.Contract.IWorkspace>();
        workspace.ChangesSinceSnapshot = "diff --git a/Half.cs b/Half.cs\n+class Half {";

        var runId = await engine.StartAsync();
        await DrainThroughDesignGateAsync(engine, runId);

        var attempts = (await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, runId))).Where(attempt => attempt.StageKey == "implement").ToList();
        Assert.Equal([AttemptState.Errored, AttemptState.Completed], attempts.Select(attempt => attempt.State));
        Assert.Contains($"{runId}/{attempts[0].Id}", workspace.Snapshots);
        var evidence = await engine.ReadAsync(session => engine.Get<IEvidence>().ListAsync(session, runId));
        var unfinished = Assert.Single(evidence, item => item.Kind == Domain.ContextAssembler.UnfinishedChangesKind);
        Assert.Equal(attempts[0].Id, unfinished.AttemptId);
        Assert.Contains("class Half", unfinished.Content, StringComparison.Ordinal);
    }

    private static async Task<GateRecord> OpenGateAsync(EngineHarness engine, string runId) =>
        (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(gate => gate.Status == GateStatus.Open);

    private static async Task DrainThroughDesignGateAsync(EngineHarness engine, string runId)
    {
        await engine.DrainAsync();
        if ((await engine.RunAsync(runId)).State == RunState.AwaitingApproval)
        {
            var gate = await OpenGateAsync(engine, runId);
            Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
            await engine.DrainAsync();
        }
    }
}
