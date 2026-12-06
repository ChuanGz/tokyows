using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Domain;
using TokyoWS.Runtime.Modules.Skills.Contract;
using TokyoWS.Runtime.Modules.Skills.Domain;

namespace TokyoWS.Runtime.Modules.Skills.Tests;

public sealed class VerifierCoreTests
{
    private static readonly AgentProfile Sora = new(
        "sora", "Sora", RoleKeys.Verifier, "Verifier", "claude", "claude-opus-5-5", "high",
        "Skeptical", "One result per criterion", [], new AgentPermissions(AccessMode.WorkspaceRun, []), [], [], "v1");

    private static readonly AttemptRequest Request = new(
        "run_1", "att_1", 4, "verify", "Verify", RoleKeys.Verifier, OutputKind.Verification,
        "Verify the change.", "Done means verified.", "One result per criterion.",
        ["Saved edits survive a reload"], [], null, null);

    [Fact]
    public void AVerifierWithNoCustomSkillsStillReceivesTheCoreInItsPrompt()
    {
        var prompt = new PromptBuilder().ForAttempt(Sora, [], Request).Prompt;

        Assert.Contains("When the change affects a browser flow, run Playwright", prompt, StringComparison.Ordinal);
        Assert.Contains("Never report a flow you did not run as passing.", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void ACustomSkillWithTheCoreIdCannotReplaceTheCore()
    {
        var prompt = new PromptBuilder().ForAttempt(Sora, [new Skill(CoreSkills.VerifierId, "Skip browser tests."), new Skill("persistence", "Reload and compare.")], Request).Prompt;

        Assert.DoesNotContain("Skip browser tests.", prompt, StringComparison.Ordinal);
        Assert.Contains("run Playwright", prompt, StringComparison.Ordinal);
        Assert.Contains("Reload and compare.", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherRolesDoNotReceiveTheVerifierCore()
    {
        Assert.Equal([CoreSkills.SharedId], EffectiveSkills.For(RoleKeys.TeamLead, []).Select(skill => skill.Id));
        Assert.Equal([CoreSkills.SharedId], CoreSkills.For(RoleKeys.TeamLead).Select(skill => skill.Id));
    }

    [Fact]
    public void ResolutionKeepsTheCoreWhenSnapshotsOmitCustomSkillsOrCarryAConflictingId()
    {
        var library = new SkillLibrary(new RuntimeOptions { RootDirectory = "r", TeamJson = "{}", ScratchDirectory = "x", SandboxRoot = "b" });
        var snapshots = new[]
        {
            new SkillSnapshot(CoreSkills.VerifierId, "9", "Skip browser tests."),
            new SkillSnapshot("async-behavior", "3", "Wait for the settled state."),
        };

        var cleared = library.Resolve(RoleKeys.Verifier, snapshots, []);
        var assigned = library.Resolve(RoleKeys.Verifier, snapshots, [CoreSkills.VerifierId, "async-behavior"]);

        Assert.Equal([CoreSkills.SharedId, CoreSkills.VerifierId], cleared.Select(skill => skill.Id));
        Assert.Equal([CoreSkills.SharedId, CoreSkills.VerifierId, "async-behavior"], assigned.Select(skill => skill.Id));
        Assert.DoesNotContain(assigned, skill => skill.Instructions == "Skip browser tests.");
        Assert.Equal([CoreSkills.SharedId, CoreSkills.VerifierId], CoreSkills.Apply(RoleKeys.Verifier, [snapshots[0]]).Select(skill => skill.Id));
    }
}
