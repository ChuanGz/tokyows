using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class StageReportsTests
{
    private static RunRecord SampleRun(string ticketKey = "GOAL-1234") =>
        new(
            "run_1",
            new WorkItem(new WorkReference("jira", ticketKey), "Fix discount rule", "Description", null, new Dictionary<string, string>(), []),
            "repo",
            null,
            null,
            "v1",
            "t1",
            RunState.Running,
            "analyze",
            1,
            "Started",
            1,
            "Operator",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null);

    private static StageDefinition Stage(int number, string key, string name, OutputKind kind) =>
        new(number, key, name, "owner", new Dictionary<string, string>(), kind, "Goal", "Purpose", "Expected", false, null, []);

    private static AttemptRecord Attempt(string id, StageDefinition stage) =>
        new(id, "run_1", stage.Key, stage.Number, stage.Name, 1, null, "owner", "Ren · Analyst", "goal_1", Triggers.Start, null, AttemptState.Completed, "Summary", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static AttemptResult Result(AttemptStatus status, string summary, DecisionRequest? decision = null, IReadOnlyList<string>? criteria = null, string? interfaceRef = null) =>
        new(status, summary, "Detailed analysis output.", null, criteria ?? [], [], interfaceRef, [], [], null, decision, [], null, null, null, null, [], [], []);

    [Fact]
    public async Task StoresSequentialAAndDReportsWithEvidenceAndSkipsStages3To5()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tokyows-reports-{Guid.NewGuid():N}.db");
        try
        {
            using var database = new Database(path);
            await database.MigrateAsync([new StagesSchema()]);
            var run = SampleRun("GOAL-42");
            var analyze = Stage(1, "analyze", "Analyze", OutputKind.Analysis);
            var design = Stage(2, "design", "Design", OutputKind.Design);
            var implement = Stage(3, "implement", "Implement", OutputKind.Implementation);
            var verify = Stage(4, "verify", "Verify", OutputKind.Verification);
            var feedback = Stage(5, "feedback", "Feedback", OutputKind.Review);

            var evidence = new[] { new EvidenceItem("kb", "Pricing ADR", "Discount applies after tax.", "Ren · Analyst") };
            var decision = new DecisionRequest(DecisionKind.Business, "Exclude promoted items?", "Yes", "Per ADR-007", "Double discounting", ["Yes", "No"]);
            var now = DateTimeOffset.UtcNow;

            await using (var session = await database.BeginAsync())
            {
                Assert.StartsWith("A-01-", await StageReports.AddIfApplicableAsync(session, run, analyze, Attempt("att_1", analyze), Result(AttemptStatus.NeedsDecision, "Clarify discount", decision), evidence, now), StringComparison.Ordinal);
                Assert.StartsWith("A-02-", await StageReports.AddIfApplicableAsync(session, run, analyze, Attempt("att_2", analyze), Result(AttemptStatus.Completed, "Scope finalized", criteria: ["Discount applies after tax."]), evidence, now), StringComparison.Ordinal);
                Assert.StartsWith("D-01-", await StageReports.AddIfApplicableAsync(session, run, design, Attempt("att_3", design), Result(AttemptStatus.Completed, "Pricing service design", interfaceRef: "IPricingRule"), evidence, now), StringComparison.Ordinal);
                Assert.Null(await StageReports.AddIfApplicableAsync(session, run, implement, Attempt("att_4", implement), Result(AttemptStatus.Completed, "Implemented"), evidence, now));
                Assert.Null(await StageReports.AddIfApplicableAsync(session, run, verify, Attempt("att_5", verify), Result(AttemptStatus.Completed, "Verified"), evidence, now));
                Assert.Null(await StageReports.AddIfApplicableAsync(session, run, feedback, Attempt("att_6", feedback), Result(AttemptStatus.Completed, "Reviewed"), evidence, now));
                await session.CommitAsync();
            }

            await using var read = await database.ReadAsync();
            var reports = await StageReports.ListAsync(read, "GOAL-42");
            Assert.Equal(["A", "A", "D"], reports.Select(report => report.StagePrefix));
            Assert.Contains("Clarification / Decision Needed", reports[0].Content, StringComparison.Ordinal);
            Assert.Contains("## Evidence", reports[0].Content, StringComparison.Ordinal);
            Assert.Contains("Discount applies after tax.", reports[0].Content, StringComparison.Ordinal);
            Assert.Empty(await StageReports.ListAsync(read, "GOAL-43"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var file in Directory.EnumerateFiles(Path.GetTempPath(), Path.GetFileName(path) + "*"))
            {
                File.Delete(file);
            }
        }
    }
}
