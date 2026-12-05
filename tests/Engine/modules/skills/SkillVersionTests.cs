using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Skills.Tests;

public sealed class SkillVersionTests
{
    [Fact]
    public async Task SkillsAreSeededFromTheSkillsDirectory()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var skills = await engine.ReadAsync(engine.Get<ISkills>().CurrentAsync);

        Assert.Contains(skills, skill => skill.SkillId == "analyze" && skill.Version == 1 && skill.Instructions.Length > 0);
    }

    [Fact]
    public async Task ASaveAndARollbackAddVersionsAndAStaleSaveIsAConflict()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var skills = engine.Get<ISkills>();
        var original = (await engine.ReadAsync(skills.CurrentAsync)).Single(skill => skill.SkillId == "analyze");

        var edited = await skills.SaveAsync(new SaveSkillCommand("s1", "analyze", 1, "Ask why twice.", "Shorter"), CancellationToken.None);
        var stale = await skills.SaveAsync(new SaveSkillCommand("s2", "analyze", 1, "Other text.", null), CancellationToken.None);
        var rolledBack = await skills.RollbackAsync(new RollbackSkillCommand("s3", "analyze", 2, 1, null), CancellationToken.None);

        Assert.Equal(2, edited.Value!.Version);
        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
        Assert.Equal(3, rolledBack.Value!.Version);
        Assert.Equal(original.Instructions, rolledBack.Value.Instructions);
        Assert.Equal(1, rolledBack.Value.RolledBackFrom);
        Assert.Equal([3, 2, 1], (await engine.ReadAsync(session => skills.HistoryAsync(session, "analyze"))).Select(skill => skill.Version));
    }

    [Fact]
    public async Task ARunKeepsTheSkillVersionsItStartedWith()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var skills = engine.Get<ISkills>();
        var runId = await engine.StartAsync();

        await skills.SaveAsync(new SaveSkillCommand("s1", "analyze", 1, "New analysis rules.", null), CancellationToken.None);

        var pinned = await engine.ReadAsync(session => skills.ForRunAsync(session, runId, ["analyze"]));
        Assert.Equal("1", Assert.Single(pinned).Version);
        var later = await engine.StartAsync("DEMO-2");
        Assert.Equal("New analysis rules.", Assert.Single(await engine.ReadAsync(session => skills.ForRunAsync(session, later, ["analyze"]))).Instructions);
    }

    [Fact]
    public async Task ATeamNamingAnUnknownSkillIsRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);
        var agents = team.Agents.Select(agent => agent.RoleKey == RoleKeys.Analyst ? agent with { Skills = ["analyze", "telepathy"] } : agent).ToList();

        var result = await engine.Get<IAgents>().SaveAsync(new SaveTeamCommand("t", 1, null, agents), CancellationToken.None);

        Assert.Contains(result.Problems, problem => problem.Contains("skill 'telepathy' does not exist", StringComparison.Ordinal));
    }
}
