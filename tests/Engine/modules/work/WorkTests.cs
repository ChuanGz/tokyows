using System.Text.Json;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Work.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Work.Tests;

public sealed class WorkTests
{
    private static readonly string[] QuestionsForPoFixture = ["Should the discount apply to returns?"];
    private static readonly string[] SuggestedCriteriaFixture = ["A returned line reverses its discount."];

    private const string Refinement = "analyst/refinement";
    private static readonly string SprintKey = $"{EngineHarness.Source}:s1";

    [Fact]
    public async Task AReadyRefinementWithoutKnowledgeSourcesFallsBackAndTheTicketCanStartARun()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var work = engine.Get<IWork>();
        engine.Answer(Refinement, Report("ready", "edge-case"));

        var queued = await work.RequestRefinementsAsync(new RequestRefinementCommand("q1", EngineHarness.Source, ["DEMO-1"]), CancellationToken.None);
        await engine.DrainAsync();

        Assert.True(queued.Succeeded, queued.Message);
        var record = Assert.Single(await engine.ReadAsync(session => work.RefinementsAsync(session, "DEMO-1")));
        Assert.Equal(RefinementState.Completed, record.State);
        Assert.Equal(RefinementVerdicts.Ready, record.Verdict);
        Assert.Equal(["Should the discount apply to returns?"], record.Report!.QuestionsForPo);
        Assert.Equal(ResearchNote.Unavailable, record.Research!.Provenance);
        Assert.NotNull(record.DurationMs);

        var started = await engine.Get<IControls>().StartRunAsync(new StartRunCommand(EngineHarness.Source, record.IssueKey, "start-1"), CancellationToken.None);
        Assert.True(started.Succeeded, started.Message);
    }

    [Fact]
    public async Task AReplyOutsideTheSchemaFailsTheRefinementAndAModelOutsideThePoolIsRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var work = engine.Get<IWork>();
        engine.Answer(Refinement, Report("probably", "risk"));

        await work.RequestRefinementsAsync(new RequestRefinementCommand("q1", EngineHarness.Source, ["DEMO-1"]), CancellationToken.None);
        await engine.DrainAsync();
        var rejected = await work.RequestRefinementsAsync(new RequestRefinementCommand("q2", EngineHarness.Source, ["DEMO-1"], Model: "gpt-0-unknown"), CancellationToken.None);

        var record = Assert.Single(await engine.ReadAsync(session => work.RefinementsAsync(session, "DEMO-1")));
        Assert.Equal(RefinementState.Failed, record.State);
        Assert.Contains("verdict 'probably'", record.Error, StringComparison.Ordinal);
        Assert.Equal(ControlErrorKind.Invalid, rejected.Error);
    }

    [Fact]
    public async Task ADropPlanRejectsBadDatesDuplicatesOutsidersAndCyclesAndAStaleRevisionConflicts()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var work = engine.Get<IWork>();

        var invalid = await work.SaveDropPlanAsync(SprintKey, new SaveDropPlanCommand("p1", 0, [
            Entry("DEMO-1", 5, 3),
            Entry("DEMO-1", 1, 2),
            Entry("DEMO-9", 1, 2),
            Entry("DEMO-2", 3, 4, "DEMO-3"),
            Entry("DEMO-3", 5, 20, "DEMO-2"),
        ]), CancellationToken.None);

        Assert.Equal(ControlErrorKind.Invalid, invalid.Error);
        Assert.Contains("DEMO-1 ends (2026-12-03) before it starts (2026-12-05).", invalid.Problems);
        Assert.Contains("DEMO-1 is planned more than once.", invalid.Problems);
        Assert.Contains("DEMO-9 is not in Sprint 1.", invalid.Problems);
        Assert.Contains(invalid.Problems, problem => problem.StartsWith("DEMO-3 is planned outside the sprint", StringComparison.Ordinal));
        Assert.Contains("The dependencies form a cycle; no ticket in it could start first.", invalid.Problems);

        var saved = await work.SaveDropPlanAsync(SprintKey, new SaveDropPlanCommand("p2", 0, [Entry("DEMO-2", 6, 8, "DEMO-1"), Entry("DEMO-1", 2, 5), Entry("DEMO-3", 2, 3)]), CancellationToken.None);
        var stale = await work.SaveDropPlanAsync(SprintKey, new SaveDropPlanCommand("p3", 0, [Entry("DEMO-1", 2, 5)]), CancellationToken.None);

        Assert.True(saved.Succeeded, string.Join(" ", saved.Problems));
        Assert.Equal(1, saved.Value!.Revision);
        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
    }

    [Fact]
    public async Task TheBoardOrdersRunsByDependencyAndWarnsAboutUnrefinedBlockers()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var work = engine.Get<IWork>();
        await work.SaveDropPlanAsync(SprintKey, new SaveDropPlanCommand("p1", 0, [Entry("DEMO-2", 6, 8, "DEMO-1"), Entry("DEMO-1", 2, 5), Entry("DEMO-3", 2, 3)]), CancellationToken.None);

        var board = (await work.BoardAsync(SprintKey, CancellationToken.None)).Value!;

        Assert.Equal(["DEMO-1", "DEMO-3", "DEMO-2"], board.StartOrder);
        Assert.Equal(3, board.Issues.Count);
        Assert.Contains(board.Warnings, warning => warning.IssueKey == "DEMO-2" && warning.Kind == "blocked");
        Assert.Equal(ControlErrorKind.NotFound, (await work.BoardAsync("jira:1", CancellationToken.None)).Error);
    }

    private static DropPlanEntry Entry(string key, int startDay, int endDay, params string[] dependsOn) =>
        new(key, "Mai", new DateOnly(2026, 12, startDay), new DateOnly(2026, 12, endDay), dependsOn, null);

    private static string Report(string verdict, string category) => JsonSerializer.Serialize(new
    {
        verdict,
        summary = "Clear goal; one open question.",
        findings = new[] { new { category, severity = "medium", text = "Returns are not mentioned." } },
        questionsForPo = QuestionsForPoFixture,
        suggestedCriteria = SuggestedCriteriaFixture,
    });
}
