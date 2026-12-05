using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Timeline.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Crew.Tests;

public sealed class TeamTests
{
    [Fact]
    public async Task Version1IsSeededFromTheTeamFileWithProfileVersions()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);

        Assert.Equal(1, team.Version);
        Assert.Equal("Ren · Analyst", team.FindByRole(RoleKeys.Analyst)!.Label);
        Assert.Equal("Kai · .NET", team.FindByRole(RoleKeys.BackendEngineer)!.Label);
        Assert.Equal("Aoi · React", team.FindByRole(RoleKeys.FrontendEngineer)!.Label);
        Assert.Equal("Team Lead", team.FindByRole(RoleKeys.TeamLead)!.Label);
        Assert.All(team.Agents, agent => Assert.StartsWith("t1+", agent.ProfileVersion, StringComparison.Ordinal));
        Assert.Empty(await engine.ReadAsync(session => engine.Get<IAgents>().ProblemsAsync(session, team.Agents)));
    }

    [Fact]
    public async Task AModelOrEffortOutsideThePoolIsRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);

        var badModel = await SaveAsync(engine, team, "m", Change(team, RoleKeys.Analyst, agent => agent with { Model = "gpt-2" }));
        var badEffort = await SaveAsync(engine, team, "e", Change(team, RoleKeys.Analyst, agent => agent with { Effort = "ludicrous" }));

        Assert.Equal(ControlErrorKind.Invalid, badModel.Error);
        Assert.Contains(badModel.Problems, problem => problem.Contains("Model 'gpt-2' is not in the pool", StringComparison.Ordinal));
        Assert.Equal(ControlErrorKind.Invalid, badEffort.Error);
        Assert.Contains(badEffort.Problems, problem => problem.Contains("Effort 'ludicrous' is not allowed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemovingARoleTheFlowNeedsOrDuplicatingARoleIsRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);
        var withoutVerifier = team.Agents.Where(agent => agent.RoleKey != RoleKeys.Verifier).ToList();
        var duplicated = team.Agents.Append(team.FindByRole(RoleKeys.Analyst)! with { Id = "ren-2" }).ToList();

        var missing = await SaveAsync(engine, team, "missing", withoutVerifier);
        var duplicate = await SaveAsync(engine, team, "dup", duplicated);

        Assert.Contains(missing.Problems, problem => problem.Contains("needs an Agent with the role 'verifier'", StringComparison.Ordinal));
        Assert.Contains(duplicate.Problems, problem => problem.Contains("Role 'analyst' has more than one Agent", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStaleExpectedVersionIsAConflict()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);
        Assert.True((await SaveAsync(engine, team, "first", team.Agents)).Succeeded);

        var stale = await SaveAsync(engine, team, "second", team.Agents);

        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
    }

    [Fact]
    public async Task AnActiveRunKeepsItsStartingTeamAndTimelineLabelsAfterATeamEdit()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());

        var before = await engine.StartAsync();
        await engine.DrainAsync();
        var run = await engine.RunAsync(before);
        Assert.Equal(RunState.AwaitingApproval, run.State);
        Assert.Equal("1", run.TeamVersion);

        var pool = engine.Get<TokyoWS.Engine.Modules.Pool.Contract.IPool>();
        var catalog = (await engine.ReadAsync(pool.CurrentAsync)).Catalog;
        var withOpus = new TokyoWS.Engine.Modules.Pool.Contract.PoolCatalog(catalog.Providers.Select(entry => entry.Name == "scripted" ? entry with { Models = [.. entry.Models, "claude-opus-5-5"] } : entry).ToList());
        Assert.True((await pool.SaveAsync(new TokyoWS.Engine.Modules.Pool.Contract.SavePoolCommand("pool", 1, withOpus), CancellationToken.None)).Succeeded);
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);
        var edited = Change(Change(team, RoleKeys.Analyst, agent => agent with { Name = "Renji" }), RoleKeys.BackendEngineer, agent => agent with { Model = "claude-opus-5-5" });
        var saved = await SaveAsync(engine, team, "edit", edited);
        Assert.True(saved.Succeeded, string.Join("; ", saved.Problems));
        Assert.Equal(2, saved.Value!.Version);

        engine.Answer(Backend, Implementation());
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());
        var gate = await engine.ReadAsync(async session => (await engine.Get<TokyoWS.Engine.Modules.Gates.Contract.IGates>().ForRunAsync(session, before)).Single());
        Assert.True((await engine.ControlAsync(before, "approve", gate.Id)).Succeeded);
        await engine.DrainAsync();

        var models = await engine.ReadAsync(session => session.QueryAsync("SELECT agent_label, model FROM usage_calls WHERE run_id = @RunId", reader => (Label: reader.Required("agent_label"), Model: reader.Required("model")), new { RunId = before }));
        Assert.Contains(models, call => call.Label == "Kai · .NET" && call.Model == "claude-sonnet-5-5");
        var handoffs = await engine.ReadAsync(session => engine.Get<IHandoffs>().ForRunAsync(session, before));
        Assert.Equal("Ren · Analyst", handoffs[0].SenderLabel);
        var timeline = await engine.ReadAsync(session => engine.Get<ITimeline>().ForRunAsync(session, before));
        Assert.Contains(timeline, entry => entry.Actor == "Ren · Analyst");
        Assert.DoesNotContain(timeline, entry => entry.Actor.Contains("Renji", StringComparison.Ordinal));

        engine.Answer(Analyst, Analysis());
        var after = await engine.StartAsync("DEMO-2");
        await engine.DrainAsync();
        Assert.Equal("2", (await engine.RunAsync(after)).TeamVersion);
        var attempts = await engine.ReadAsync(session => engine.Get<IStages>().AttemptsAsync(session, after));
        Assert.Equal("Renji · Analyst", attempts[0].AgentLabel);
    }

    private static Task<VersionResult<TeamVersion>> SaveAsync(EngineHarness engine, TeamVersion team, string requestId, IReadOnlyList<AgentProfileSnapshot> agents) =>
        engine.Get<IAgents>().SaveAsync(new SaveTeamCommand(requestId, team.Version, "test", agents), CancellationToken.None);

    private static List<AgentProfileSnapshot> Change(TeamVersion team, string role, Func<AgentProfileSnapshot, AgentProfileSnapshot> change) =>
        Change(team.Agents, role, change);

    private static List<AgentProfileSnapshot> Change(IReadOnlyList<AgentProfileSnapshot> agents, string role, Func<AgentProfileSnapshot, AgentProfileSnapshot> change) =>
        agents.Select(agent => agent.RoleKey == role ? change(agent) : agent).ToList();
}
