using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Domain;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Prompts.Tests;

public sealed class CommunicationCoreTests
{
    private const string Marker = "# Skill: team-communication";

    private static AgentProfile Profile(string roleKey) => new(
        roleKey, roleKey, roleKey, roleKey, "claude", "claude-opus-5-5", "high",
        "Direct", "Short", [], new AgentPermissions(AccessMode.ReadOnly, []), [], [], "v1");

    private static int Count(string prompt) => prompt.Split(Marker).Length - 1;

    [Theory]
    [InlineData(RoleKeys.Analyst)]
    [InlineData(RoleKeys.Architect)]
    [InlineData(RoleKeys.BackendEngineer)]
    [InlineData(RoleKeys.FrontendEngineer)]
    [InlineData(RoleKeys.Verifier)]
    [InlineData(RoleKeys.Reviewer)]
    [InlineData(RoleKeys.TeamLead)]
    public void EveryRoleReceivesTheSharedCoreOnceInAnAttemptPrompt(string roleKey)
    {
        var request = new AttemptRequest("run_1", "att_1", 1, "stage", "Stage", roleKey, OutputKind.Review, "Goal.", "Purpose.", "Output.", [], [], null, null);

        var prompt = new PromptBuilder().ForAttempt(Profile(roleKey), [new Skill(CoreSkills.SharedId, "Be vague.")], request).Prompt;

        Assert.Equal(1, Count(prompt));
        Assert.DoesNotContain("Be vague.", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void RefinementAnswersGuidanceAndEvaluationPromptsCarryTheSharedCore()
    {
        var builder = new PromptBuilder();
        var analyst = Profile(RoleKeys.Analyst);
        var lead = Profile(RoleKeys.TeamLead);
        var trace = new[] { new TraceStep("Step", "Approach", null, null, null) };

        var refinement = builder.ForRefinement(analyst, [], new RefinementRequest("ref_1", "PROJ-1", "Ticket text", []));
        var answer = builder.ForAnswer(analyst, [], new QuestionRequest("run_1", "Aoi", RoleKeys.Architect, "Which rule?", [], null));
        var guidance = builder.ForGuidance(lead, [], [], new GuidanceRequest("run_1", "Aoi", RoleKeys.FrontendEngineer, 3, "Implement", "Goal", "Purpose", "Why?", RequestType.Ideas, null, trace, null));
        var evaluation = builder.ForEvaluation(lead, [], new EvaluationRequest("prop_1", "Skill", "Evidence", "Before", "After", ["Clear"]));

        Assert.All(new[] { refinement, answer, guidance, evaluation }, package => Assert.Equal(1, Count(package.Prompt)));
    }
}
