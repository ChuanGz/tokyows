using System.Text.Json;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Engine.Modules.Selection.Domain;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Selection.Tests;

public sealed class ModelRouterTests
{
    [Theory]
    [InlineData("errored", "Aoi: the model call failed. You've hit your 5-hour limit · resets 11:20pm (Asia/Bangkok)", ExecutionOutcome.QuotaExceeded)]
    [InlineData("errored", "Kai: the model call failed. Codex exited with code 1. {\"type\":\"turn.failed\",\"error\":{\"message\":\"You’ve hit your usage limit.\"}}", ExecutionOutcome.QuotaExceeded)]
    [InlineData("errored", "Ren: the model call failed. Failed to read prompt from stdin: input is not valid UTF-8", ExecutionOutcome.TransientError)]
    [InlineData("errored", "The Claude CLI ('claude') is not installed or not on PATH.", ExecutionOutcome.ProviderUnavailable)]
    [InlineData("failed", "I could not verify any criterion. PowerShell was denied in don't-ask mode.", ExecutionOutcome.PermissionDenied)]
    [InlineData("failed", "The workspace policy blocked source reads, so the design could not be verified.", ExecutionOutcome.PermissionDenied)]
    [InlineData("failed", "The DEMO-1 design is blocked on source access. The workspace execution policy rejected read commands.", ExecutionOutcome.PermissionDenied)]
    [InlineData("failed", "The build fails after the change.", ExecutionOutcome.TechnicalFailure)]
    [InlineData("completed", "Done.", ExecutionOutcome.Success)]
    public void OutcomesAreClassifiedFromRealM1Messages(string status, string summary, ExecutionOutcome expected)
    {
        var result = AttemptResult.Error(summary) with
        {
            Status = status switch { "failed" => AttemptStatus.Failed, "completed" => AttemptStatus.Completed, _ => AttemptStatus.Errored },
        };

        Assert.Equal(expected, OutcomeClassifier.Classify(result));
    }

    [Fact]
    public void TiersAreTriedTargetFirstThenStrongerThenWeaker()
    {
        Assert.Equal([1, 2, 3, 0], ModelRouter.Order(1, 0, 3));
        Assert.Equal([2, 1], ModelRouter.Order(2, 1, 2));
    }

    [Fact]
    public async Task AQuotaErrorBlocksOnlyItsScopeAndTheNextAttemptUsesAnotherScope()
    {
        await using var engine = await EngineHarness.CreateAsync();
        await AddCandidateAsync(engine, "T2", new TierCandidate("scripted", "claude-opus-5-5", "medium", "second-account"));
        var kai = engine.Get<IAgents>().Latest.FindByRole(RoleKeys.BackendEngineer)!;
        var router = engine.Get<ISelection>();

        var first = await WriteAsync(engine, session => router.SelectAsync(session, "run-1", "att-1", "goal-1", kai, CancellationToken.None));
        Assert.Equal("claude-sonnet-5-5", first.Agent!.Model);

        var outcome = await WriteAsync(engine, session => router.RecordOutcomeAsync(session, "att-1", "implement", AttemptResult.Error("You've hit your 5-hour limit")));
        var second = await WriteAsync(engine, session => router.SelectAsync(session, "run-1", "att-2", "goal-1", kai, CancellationToken.None));

        Assert.Equal(ExecutionOutcome.QuotaExceeded, outcome);
        Assert.Equal("claude-opus-5-5", second.Agent!.Model);
        var selections = await engine.ReadAsync(session => router.ForRunAsync(session, "run-1"));
        Assert.Contains("quota scope 'scripted' is blocked", selections[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOwnStageTechnicalFailureRaisesTheTierButAnUpstreamCauseDoesNot()
    {
        await using var engine = await EngineHarness.CreateAsync();
        await AddCandidateAsync(engine, "T3", new TierCandidate("scripted", "claude-opus-5-5", "high"));
        var kai = engine.Get<IAgents>().Latest.FindByRole(RoleKeys.BackendEngineer)!;
        var router = engine.Get<ISelection>();
        var failed = JsonSerializer.Deserialize<AttemptResult>(Failed(), JsonOptions)!;

        await WriteAsync(engine, session => router.SelectAsync(session, "run-1", "a1", "goal", kai, CancellationToken.None));
        await WriteAsync(engine, session => router.RecordOutcomeAsync(session, "a1", "implement", failed with { Status = AttemptStatus.Failed, Diagnosis = failed.Diagnosis! with { RootStageKey = "design" } }));
        var afterUpstream = await WriteAsync(engine, session => router.SelectAsync(session, "run-1", "a2", "goal", kai, CancellationToken.None));
        await WriteAsync(engine, session => router.RecordOutcomeAsync(session, "a2", "implement", failed with { Status = AttemptStatus.Failed }));
        var afterOwn = await WriteAsync(engine, session => router.SelectAsync(session, "run-1", "a3", "goal", kai, CancellationToken.None));

        Assert.NotNull(afterUpstream.Agent);
        Assert.NotNull(afterOwn.Agent);
        var tiers = (await engine.ReadAsync(session => router.ForRunAsync(session, "run-1"))).Select(selection => selection.Tier);
        Assert.Equal(["T2", "T2", "T3"], tiers);
    }

    [Fact]
    public async Task APermissionRefusalBlocksTheRunWithoutAskingTheTeamLead()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, Implementation());
        engine.Answer(Verifier, Denied());

        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var gate = await engine.ReadAsync(async session => (await engine.Get<TokyoWS.Engine.Modules.Gates.Contract.IGates>().ForRunAsync(session, runId)).Single());
        Assert.True((await engine.ControlAsync(runId, "approve", gate.Id)).Succeeded);
        await engine.DrainAsync();

        var run = await engine.RunAsync(runId);
        Assert.Equal(RunState.Blocked, run.State);
        var alerts = await engine.ReadAsync(session => engine.Get<IAlerts>().ForRunAsync(session, runId));
        Assert.Contains(alerts, alert => alert.Title.Contains("was denied a permission", StringComparison.Ordinal));
        Assert.Empty(await engine.ReadAsync(session => engine.Get<IEscalations>().ForRunAsync(session, runId)));
    }

    private static readonly JsonSerializerOptions JsonOptions = Kernel.EngineJson.Options;

    private static string Denied() => JsonSerializer.Serialize(
        new
        {
            status = "failed",
            summary = "I could not verify any criterion. PowerShell was denied in don't-ask mode.",
            output = string.Empty,
            trace = new[] { new { step = "dotnet test", approach = "Run the tests", blocker = "Command denied", diagnosis = "Sandbox policy", evidence = "Tool error" } },
            diagnosis = new { known = true, cause = "The sandbox denied the command.", rootStage = (string?)null, confident = "Denied", unsure = (string?)null },
            requestType = "ideas",
            unresolvedQuestion = "Can the user allow dotnet test?",
        },
        JsonOptions);

    private static async Task AddCandidateAsync(EngineHarness engine, string tier, TierCandidate candidate)
    {
        var pool = engine.Get<IPool>();
        var current = await engine.ReadAsync(pool.CurrentAsync);
        var scripted = current.Catalog.Find("scripted")!;
        var providers = current.Catalog.Providers.Select(entry => entry == scripted ? entry with { Models = [.. entry.Models, candidate.Model] } : entry).ToList();
        var tiers = current.Catalog.Tiers!.Select(entry => entry.Key == tier ? entry with { Candidates = [.. entry.Candidates, candidate] } : entry).ToList();
        var saved = await pool.SaveAsync(new SavePoolCommand(Guid.NewGuid().ToString(), current.Version, new PoolCatalog(providers, tiers)), CancellationToken.None);
        Assert.True(saved.Succeeded, string.Join("; ", saved.Problems));
    }

    private static async Task<T> WriteAsync<T>(EngineHarness engine, Func<DbSession, Task<T>> write)
    {
        await using var session = await engine.Get<Database>().BeginAsync();
        var value = await write(session);
        await session.CommitAsync();
        return value;
    }
}
