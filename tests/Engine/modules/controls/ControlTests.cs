using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Tests;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Controls.Tests;

public sealed class ControlTests
{
    [Theory]
    [InlineData("ROUTED-1", null, "web")]
    [InlineData("ROUTED-1", "repo", "repo")]
    [InlineData("DEMO-1", null, "repo")]
    public async Task StartBindsTheCheckoutSelectedForTheItem(string key, string? selected, string expected)
    {
        await using var engine = await EngineHarness.CreateAsync();
        var result = await engine.Get<IControls>().StartRunAsync(new StartRunCommand(EngineHarness.Source, key, "start", selected), CancellationToken.None);
        Assert.True(result.Succeeded, result.Message);
        var run = await engine.RunAsync(result.RunId!);
        Assert.Equal(expected, run.RepositoryKey);
        Assert.Equal(expected, Path.GetFileName(run.WorkspacePath));
    }

    [Fact]
    public async Task ACommandBasedOnAStaleRevisionIsRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var (runId, gate) = await AwaitDesignApprovalAsync(engine);
        var run = await engine.RunAsync(runId);

        var stale = await engine.Get<IControls>().ApplyAsync(runId, new RunControlCommand(ControlActions.Approve, run.Revision - 1, "r-1", gate.Id), CancellationToken.None);

        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
        Assert.Equal(RunState.AwaitingApproval, (await engine.RunAsync(runId)).State);
    }

    [Fact]
    public async Task RepeatingARequestReturnsTheFirstResultAndChangesNothing()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var (runId, gate) = await AwaitDesignApprovalAsync(engine);
        var run = await engine.RunAsync(runId);
        var command = new RunControlCommand(ControlActions.Approve, run.Revision, "approve-once", gate.Id);

        var first = await engine.Get<IControls>().ApplyAsync(runId, command, CancellationToken.None);
        var again = await engine.Get<IControls>().ApplyAsync(runId, command, CancellationToken.None);
        var reused = await engine.Get<IControls>().ApplyAsync(runId, command with { Note = "different" }, CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.Equal(first, again);
        Assert.Equal(ControlErrorKind.Conflict, reused.Error);
    }

    [Fact]
    public async Task StartingARunForAMissingWorkItemFailsClearly()
    {
        await using var engine = await EngineHarness.CreateAsync();

        var result = await engine.Get<IControls>().StartRunAsync(new StartRunCommand(EngineHarness.Source, "MISSING", "start-1"), CancellationToken.None);

        Assert.Equal(ControlErrorKind.NotFound, result.Error);
    }

    [Fact]
    public async Task CancelEndsTheRunAndLaterResultsAreNotActedOn()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        var runId = await engine.StartAsync();

        Assert.True((await engine.ControlAsync(runId, ControlActions.Cancel, note: "Wrong item.")).Succeeded);
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Cancelled, run.State);
        Assert.Equal("analyze", run.StageKey);
        Assert.False((await engine.ControlAsync(runId, ControlActions.Cancel)).Succeeded);
    }

    private static async Task<(string RunId, GateRecord Gate)> AwaitDesignApprovalAsync(EngineHarness engine)
    {
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var gate = (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(gate => gate.Status == GateStatus.Open);
        return (runId, gate);
    }
}
