using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Domain;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Prompts.Tests;

public sealed class PromptBuilderTests
{
    private static readonly AgentProfile Kai = new(
        "kai", "Kai", RoleKeys.BackendEngineer, ".NET Backend Engineer", "claude", "claude-opus-5-5", "high",
        "Careful", "Small diffs", ["implement-dotnet"], new AgentPermissions(AccessMode.WorkspaceWrite, []), [], [], "v1");

    [Fact]
    public void ThePromptTellsTheAgentWhoItIsWhereItIsAndWhyTheStageMatters()
    {
        var request = new AttemptRequest(
            "run_1", "att_1", 3, "implement", "Implement", RoleKeys.BackendEngineer, OutputKind.Implementation,
            "Implement the discount.", "Verify checks this change against the criteria.", "The change and a summary.",
            ["Lines with 10+ units get 5 % off"], [new ContextSection("Handoff from Rei · Architect", "Add a discount step.")], "C:/data/w", "backend");

        var package = new PromptBuilder().ForAttempt(Kai, [new Skill("implement-dotnet", "Run dotnet test before finishing.")], request);

        Assert.Contains("Kai · .NET Backend Engineer", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("Stage: 3 · Implement", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("Assignment area: backend", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("Why it matters for the whole work: Verify checks this change", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("1. Lines with 10+ units get 5 % off", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("# Handoff from Rei · Architect", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("Run dotnet test before finishing.", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("\"trace\"", package.Prompt, StringComparison.Ordinal);

        using var schema = JsonDocument.Parse(package.OutputSchemaJson);
        Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());

        Assert.True(
            package.Prompt.IndexOf("# How to report", StringComparison.Ordinal)
            < package.Prompt.IndexOf("# Handoff from Rei · Architect", StringComparison.Ordinal));
    }

    [Fact]
    public void AnalysisOutputRulesRequireKbGroundingAndTeamSignoffBeforePromotingAssumptions()
    {
        var request = new AttemptRequest(
            "run_2", "att_2", 1, "analyze", "Analyze", RoleKeys.Analyst, OutputKind.Analysis,
            "Analyze the ticket.", "Downstream stages rely on ACs.", "Scope and ACs.",
            [], [new ContextSection("Work item", "PROJ-1: Update rule")], null, null);

        var package = new PromptBuilder().ForAttempt(Kai, [], request);

        Assert.Contains("knowledge base first", package.Prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unverified input", package.Prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("formal logic or mathematical notation", package.Prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheTeamLeadSeesTheLessonsTheOperatorTaughtBeforeTheRequest()
    {
        var request = new GuidanceRequest(
            "run_3", "Aoi · React", RoleKeys.FrontendEngineer, 3, "Implement", "Implement progress().", "Verify checks it.",
            "Where should the empty case go?", RequestType.Ideas, null, [], null,
            Lessons: ["GOAL-3: Aoi asked about NaN% → Name every boundary case: empty, none done, all done."]);

        var package = new PromptBuilder().ForGuidance(Kai, [], [], request);

        Assert.Contains("# Lessons the operator taught the team in earlier runs", package.Prompt, StringComparison.Ordinal);
        Assert.Contains("- GOAL-3: Aoi asked about NaN% → Name every boundary case", package.Prompt, StringComparison.Ordinal);
        Assert.True(
            package.Prompt.IndexOf("# Lessons the operator taught", StringComparison.Ordinal)
            < package.Prompt.IndexOf("# Request for guidance", StringComparison.Ordinal));
    }
}
