using System.Text.Json;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Growth.Tests;

public sealed class GrowthTests
{
    private static readonly int[] BeforeScoresFixture = [2, 4, 4, 3];
    private static readonly int[] AfterScoresFixture = [4, 4, 4, 4];
    private static readonly string[] RisksFixture = ["Slightly longer analysis."];

    private const string Evaluation = "team-lead/evaluation";
    private const string NewInstructions = "Ask for the rounding rule before writing criteria.";

    [Fact]
    public async Task ASkillProposalIsEvaluatedApprovedActivatedAsANewVersionAndRolledBackInOneStep()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var growth = engine.Get<IGrowth>();
        var skills = engine.Get<ISkills>();
        var original = (await engine.ReadAsync(skills.CurrentAsync)).Single(skill => skill.SkillId == "analyze");

        var draft = (await growth.CreateAsync(SkillProposal("c1"), CancellationToken.None)).Value!;
        var activateEarly = await growth.ActivateAsync(draft.Id, new ProposalActionCommand("a0", draft.Revision), CancellationToken.None);
        var approveEarly = await growth.ApproveAsync(draft.Id, new ProposalActionCommand("p0", draft.Revision), CancellationToken.None);

        Assert.Equal(ProposalStatus.Draft, draft.Status);
        Assert.Equal(original.Version, draft.BaseVersion);
        Assert.Equal(ControlErrorKind.NotAllowed, activateEarly.Error);
        Assert.Equal(ControlErrorKind.NotAllowed, approveEarly.Error);

        engine.Answer(Evaluation, Judgement("better"));
        var evaluating = (await growth.EvaluateAsync(draft.Id, new ProposalActionCommand("e1", draft.Revision), CancellationToken.None)).Value!;
        await engine.DrainAsync();
        var evaluated = await FindAsync(engine, draft.Id);

        Assert.Equal(ProposalStatus.Evaluating, evaluating.Status);
        Assert.Equal(ProposalStatus.Evaluated, evaluated.Status);
        Assert.Equal(EvaluationVerdicts.Better, evaluated.Evaluation!.Result!.Verdict);
        Assert.Equal([2, 4, 4, 3], evaluated.Evaluation.Result.BeforeScores);

        var approved = (await growth.ApproveAsync(draft.Id, new ProposalActionCommand("p1", evaluated.Revision), CancellationToken.None)).Value!;
        var active = (await growth.ActivateAsync(draft.Id, new ProposalActionCommand("a1", approved.Revision), CancellationToken.None)).Value!;

        Assert.Equal("Operator", approved.ApprovedBy);
        Assert.Equal(ProposalStatus.Active, active.Status);
        Assert.Equal(original.Version, active.PredecessorVersion);
        Assert.Equal(original.Version + 1, active.ActivatedVersion);
        Assert.Equal(NewInstructions, (await engine.ReadAsync(skills.CurrentAsync)).Single(skill => skill.SkillId == "analyze").Instructions);

        var rolledBack = (await growth.RollbackAsync(draft.Id, new ProposalActionCommand("r1", active.Revision), CancellationToken.None)).Value!;
        var restored = (await engine.ReadAsync(skills.CurrentAsync)).Single(skill => skill.SkillId == "analyze");

        Assert.Equal(ProposalStatus.RolledBack, rolledBack.Status);
        Assert.Equal(original.Version + 2, restored.Version);
        Assert.Equal(original.Instructions, restored.Instructions);
    }

    [Fact]
    public async Task ActivationConflictsWhenTheTargetChangedAfterDraftingAndAFailedEvaluationCanBeRetried()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var growth = engine.Get<IGrowth>();
        var draft = (await growth.CreateAsync(SkillProposal("c1"), CancellationToken.None)).Value!;

        engine.Answer(Evaluation, """{"verdict":"amazing","beforeScores":[],"afterScores":[],"rationale":"","risks":[]}""");
        await growth.EvaluateAsync(draft.Id, new ProposalActionCommand("e1", 1), CancellationToken.None);
        await engine.DrainAsync();
        var failed = await FindAsync(engine, draft.Id);
        Assert.Equal(ProposalStatus.EvaluationFailed, failed.Status);

        engine.Answer(Evaluation, Judgement("better"));
        await growth.EvaluateAsync(draft.Id, new ProposalActionCommand("e2", failed.Revision), CancellationToken.None);
        await engine.DrainAsync();
        var evaluated = await FindAsync(engine, draft.Id);
        var approved = (await growth.ApproveAsync(draft.Id, new ProposalActionCommand("p1", evaluated.Revision), CancellationToken.None)).Value!;

        await engine.Get<ISkills>().SaveAsync(new SaveSkillCommand("other", "analyze", draft.BaseVersion, "Someone else's edit.", null), CancellationToken.None);
        var activated = await growth.ActivateAsync(draft.Id, new ProposalActionCommand("a1", approved.Revision), CancellationToken.None);

        Assert.Equal(ControlErrorKind.Conflict, activated.Error);
        Assert.Equal(ProposalStatus.Approved, (await FindAsync(engine, draft.Id)).Status);
    }

    [Fact]
    public async Task AnAgentProposalBumpsTheTeamVersionAndRollsBackToThePreviousProfile()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var growth = engine.Get<IGrowth>();
        var agents = engine.Get<IAgents>();
        var verifier = (await engine.ReadAsync(agents.CurrentAsync)).FindByRole(RoleKeys.Verifier)!;
        var changed = verifier with { Style = verifier.Style + " Read the failing test output before proposing a fix." };

        var bad = await growth.CreateAsync(new CreateProposalCommand("c0", GrowthTargets.Agent, verifier.Id, "Two things", "Evidence.", new ProposalChange("text", changed)), CancellationToken.None);
        var draft = (await growth.CreateAsync(new CreateProposalCommand("c1", GrowthTargets.Agent, verifier.Id, "Read failures first", "The Verifier guessed at causes twice.", new ProposalChange(Agent: changed)), CancellationToken.None)).Value!;
        engine.Answer(Evaluation, Judgement("better"));
        await growth.EvaluateAsync(draft.Id, new ProposalActionCommand("e1", 1), CancellationToken.None);
        await engine.DrainAsync();
        var approved = (await growth.ApproveAsync(draft.Id, new ProposalActionCommand("p1", (await FindAsync(engine, draft.Id)).Revision), CancellationToken.None)).Value!;
        var active = (await growth.ActivateAsync(draft.Id, new ProposalActionCommand("a1", approved.Revision), CancellationToken.None)).Value!;

        Assert.Equal(ControlErrorKind.Invalid, bad.Error);
        Assert.Equal(2, active.ActivatedVersion);
        Assert.Equal(changed.Style, (await engine.ReadAsync(agents.CurrentAsync)).FindByRole(RoleKeys.Verifier)!.Style);

        await growth.RollbackAsync(draft.Id, new ProposalActionCommand("r1", active.Revision), CancellationToken.None);
        var team = await engine.ReadAsync(agents.CurrentAsync);
        Assert.Equal(3, team.Version);
        Assert.Equal(verifier.Style, team.FindByRole(RoleKeys.Verifier)!.Style);
    }

    [Fact]
    public async Task ARoleFailingTheSameStageInTwoRunsIsARecurringFailureSignal()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Failed(), Analysis(), Failed(), Analysis());
        await engine.StartAsync("DEMO-1");
        await engine.DrainAsync();
        await engine.StartAsync("DEMO-2");
        await engine.DrainAsync();

        var signals = await engine.ReadAsync(engine.Get<IGrowth>().SignalsAsync);

        var signal = Assert.Single(signals, signal => signal.Kind == SignalKinds.RecurringFailure && signal.Key.EndsWith("analyst@analyze", StringComparison.Ordinal));
        Assert.Equal(2, signal.RunIds.Count);
        Assert.Equal(GrowthTargets.Agent, signal.SuggestedTargetKind);
    }

    private static CreateProposalCommand SkillProposal(string requestId) =>
        new(requestId, GrowthTargets.Skill, "analyze", "Ask for rounding first", "The Analyst missed the rounding rule in two runs.", new ProposalChange(NewInstructions), "recurring-failure:analyst@analyze");

    private static async Task<ProposalRecord> FindAsync(EngineHarness engine, string id) =>
        (await engine.ReadAsync(engine.Get<IGrowth>().ListAsync)).Single(proposal => proposal.Id == id);

    private static string Judgement(string verdict) => JsonSerializer.Serialize(new
    {
        verdict,
        beforeScores = BeforeScoresFixture,
        afterScores = AfterScoresFixture,
        rationale = "The new rule asks for the missing input up front.",
        risks = RisksFixture,
    });
}
