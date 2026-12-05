using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class StageReportWriterTests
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
    public void WritesSequentialAAndDReportsWithEvidenceAndSkipsStages3To5()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tokyows-reports-{Guid.NewGuid():N}");
        try
        {
            var run = SampleRun("GOAL-42");
            var analyze = Stage(1, "analyze", "Analyze", OutputKind.Analysis);
            var design = Stage(2, "design", "Design", OutputKind.Design);
            var implement = Stage(3, "implement", "Implement", OutputKind.Implementation);
            var verify = Stage(4, "verify", "Verify", OutputKind.Verification);
            var feedback = Stage(5, "feedback", "Feedback", OutputKind.Review);

            var evidence = new[] { new EvidenceItem("kb", "Pricing ADR", "Discount applies after tax.", "Ren · Analyst") };
            var decision = new DecisionRequest(DecisionKind.Business, "Exclude promoted items?", "Yes", "Per ADR-007", "Double discounting", ["Yes", "No"]);

            var a1 = StageReportWriter.WriteIfApplicable(root, run, analyze, Attempt("att_1", analyze), Result(AttemptStatus.NeedsDecision, "Clarify discount", decision), evidence);
            var a2 = StageReportWriter.WriteIfApplicable(root, run, analyze, Attempt("att_2", analyze), Result(AttemptStatus.Completed, "Scope finalized", criteria: ["Discount applies after tax."]), evidence);
            var d1 = StageReportWriter.WriteIfApplicable(root, run, design, Attempt("att_3", design), Result(AttemptStatus.Completed, "Pricing service design", interfaceRef: "IPricingRule"), evidence);

            var i1 = StageReportWriter.WriteIfApplicable(root, run, implement, Attempt("att_4", implement), Result(AttemptStatus.Completed, "Implemented"), evidence);
            var v1 = StageReportWriter.WriteIfApplicable(root, run, verify, Attempt("att_5", verify), Result(AttemptStatus.Completed, "Verified"), evidence);
            var f1 = StageReportWriter.WriteIfApplicable(root, run, feedback, Attempt("att_6", feedback), Result(AttemptStatus.Completed, "Reviewed"), evidence);

            Assert.NotNull(a1);
            Assert.NotNull(a2);
            Assert.NotNull(d1);
            Assert.Null(i1);
            Assert.Null(v1);
            Assert.Null(f1);

            Assert.StartsWith("A-01-", Path.GetFileName(a1!), StringComparison.Ordinal);
            Assert.StartsWith("A-02-", Path.GetFileName(a2!), StringComparison.Ordinal);
            Assert.StartsWith("D-01-", Path.GetFileName(d1!), StringComparison.Ordinal);

            var a1Text = File.ReadAllText(a1!);
            Assert.Contains("Clarification / Decision Needed", a1Text, StringComparison.Ordinal);
            Assert.Contains("## Evidence", a1Text, StringComparison.Ordinal);
            Assert.Contains("Discount applies after tax.", a1Text, StringComparison.Ordinal);

            var files = Directory.GetFiles(Path.Combine(root, "GOAL-42"));
            Assert.Equal(3, files.Length);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void SanitizesPathTraversalTicketKeysInsideReportsRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tokyows-reports-{Guid.NewGuid():N}");
        try
        {
            var run = SampleRun("..\\..\\outside");
            var analyze = Stage(1, "analyze", "Analyze", OutputKind.Analysis);
            var path = StageReportWriter.WriteIfApplicable(root, run, analyze, Attempt("att_1", analyze), Result(AttemptStatus.Completed, "Scope finalized"), []);

            Assert.NotNull(path);
            Assert.StartsWith(Path.GetFullPath(root), Path.GetFullPath(path!), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
