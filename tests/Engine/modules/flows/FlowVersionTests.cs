using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Flows.Domain;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Flows.Tests;

public sealed class FlowVersionTests
{
    private static readonly HashSet<string> Roles = [RoleKeys.Analyst, RoleKeys.Architect, RoleKeys.BackendEngineer, RoleKeys.FrontendEngineer, RoleKeys.Verifier, RoleKeys.Reviewer];

    [Fact]
    public async Task TheSeededFlowIsValid()
    {
        await using var engine = await EngineHarness.CreateAsync();
        Assert.Empty(engine.Get<IFlows>().Validate(engine.Get<IFlows>().Active, Roles));
    }

    [Fact]
    public async Task AnOrphanStageAnUngatedImplementationAndUnknownRolesAreRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var flow = engine.Get<IFlows>().Active;
        var stages = flow.Stages.Select(stage => stage.Key switch
        {
            "analyze" => stage with { OwnerRole = null },
            "design" => stage with { GateAfter = null },
            "verify" => stage with { OwnerRole = "tester" },
            _ => stage,
        }).ToList();

        var problems = FlowValidator.Validate(flow with { Stages = stages }, Roles);

        Assert.Contains(problems, problem => problem.Subject == "analyze" && problem.Message.Contains("no owner", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Subject == "implement" && problem.Message.Contains("before any the operator gate", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Subject == "verify" && problem.Message.Contains("'tester'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ForwardReworkUnguardedReworkLoopsAndBrokenNumberingAreRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var flow = engine.Get<IFlows>().Active;
        var stages = flow.Stages.Select(stage => stage.Key == "design" ? stage with { ReworkTargets = ["verify"] } : stage).ToList();
        stages[4] = stages[4] with { Number = 7 };

        var problems = FlowValidator.Validate(flow with { Stages = stages, Limits = flow.Limits with { MaxReworksPerRun = 0 } }, Roles);

        Assert.Contains(problems, problem => problem.Message.Contains("not an earlier stage", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Message.Contains("no rework limit", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Message.Contains("found 7 at position 5", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARunInFlightFinishesOnItsFlowAfterANewVersionIsActivatedAndRollbackRestoresTheOldOne()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var flows = engine.Get<IFlows>();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, Implementation());
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());
        var before = await engine.StartAsync();
        await engine.DrainAsync();
        var original = flows.Active;

        var renamed = original with { Stages = original.Stages.Select(stage => stage.Key == "verify" ? stage with { Name = "Prove" } : stage).ToList() };
        var activated = await flows.ActivateAsync(new ActivateFlowCommand("flow-2", 1, renamed, "Rename Verify"), Roles, CancellationToken.None);
        Assert.True(activated.Succeeded, string.Join("; ", activated.Problems));
        Assert.Equal(2, activated.Value!.Revision);
        Assert.NotEqual(original.Version, flows.Active.Version);

        var gate = await engine.ReadAsync(async session => (await engine.Get<IGates>().ForRunAsync(session, before)).Single());
        Assert.True((await engine.ControlAsync(before, "approve", gate.Id)).Succeeded);
        await engine.DrainAsync();

        var run = await engine.RunAsync(before);
        Assert.Equal(original.Version, run.FlowVersion);
        Assert.Equal(RunState.AwaitingCompletionConfirmation, run.State);
        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, before));
        Assert.Contains(attempts, attempt => attempt.StageKey == "verify" && attempt.StageName == "Verify");

        var stale = await flows.ActivateAsync(new ActivateFlowCommand("flow-3", 1, original, null), Roles, CancellationToken.None);
        Assert.Equal(ControlErrorKind.Conflict, stale.Error);

        var rolledBack = await flows.RollbackAsync(new RollbackFlowCommand("flow-4", 2, 1, null), Roles, CancellationToken.None);
        Assert.True(rolledBack.Succeeded, rolledBack.Message);
        Assert.Equal(original.Version, flows.Active.Version);
        Assert.Equal(1, rolledBack.Value!.History[0].RolledBackFrom);
    }
}
