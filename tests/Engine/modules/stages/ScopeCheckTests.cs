using System.Text.Json.Nodes;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Stages.Tests;

public sealed class ScopeCheckTests
{
    [Fact]
    public async Task ChangesOutsideThePlanAndEvidenceForMissingFilesAreNotedWithoutBlocking()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var design = JsonNode.Parse(Design())!;
        design["plannedFiles"] = new JsonArray("src/Pricing/");
        var implementation = JsonNode.Parse(Implementation())!;
        implementation["evidence"] = new JsonArray(new JsonObject { ["kind"] = "test", ["title"] = "Tests", ["content"] = "Covered in `tests/PriceTests.cs:12`." });
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, design.ToJsonString());
        engine.Answer(Backend, implementation.ToJsonString());
        engine.Answer(Verifier, Verified());
        engine.Answer(Reviewer, Reviewed());

        var runId = await engine.StartAsync();
        await engine.DrainAsync();
        var gate = (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(item => item.Status == GateStatus.Open);
        Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
        await engine.DrainAsync();

        var findings = await engine.ReadAsync(session => engine.Get<IEvidence>().FindingsAsync(session, runId));
        var noted = findings.Where(finding => finding.StageKey == "implement").ToList();
        Assert.Equal(2, noted.Count);
        Assert.All(noted, finding => Assert.False(finding.Blocking));
        Assert.Contains(noted, finding => finding.Text.Contains("outside the design's planned files: Price.cs", StringComparison.Ordinal));
        Assert.Contains(noted, finding => finding.Text.Contains("not in the working copy: tests/PriceTests.cs", StringComparison.Ordinal));
        Assert.NotEqual(RunState.Blocked, (await engine.RunAsync(runId)).State);
    }

    [Fact]
    public void APlanCoversExactFilesAndFoldersAndNoPlanMeansNoCheck()
    {
        const string diff = "diff --git a/src/Api/Orders.cs b/src/Api/Orders.cs\r\n+x\ndiff --git a/docs/a.md b/docs/a.md\n+y\ndiff --git a/README.md b/README.md\n";

        var finding = ScopeChecks.OutsidePlan([@"src\Api/", "./docs/a.md"], diff);

        Assert.Equal("Changed files outside the design's planned files: README.md. The change summary should say why.", finding!.Text);
        Assert.Null(ScopeChecks.OutsidePlan([], diff));
        Assert.Null(ScopeChecks.OutsidePlan(["src/", "docs/", "readme.md"], diff));
    }

    [Theory]
    [InlineData("src/Price.cs:12:5", "src/Price.cs")]
    [InlineData("tests/a.spec.ts.", "tests/a.spec.ts")]
    [InlineData("src/web/App.tsx:", "src/web/App.tsx")]
    [InlineData("https://example.com/a.js", null)]
    [InlineData("/etc/passwd.txt", null)]
    [InlineData("../outside/a.cs", null)]
    [InlineData("C:/data/a.cs", null)]
    [InlineData("and/or", null)]
    [InlineData("1.5/2.0", null)]
    [InlineData("src/.hidden.ts", null)]
    [InlineData("src/a.verylongext", null)]
    public void OnlyRelativeFilePathsCountAsCitations(string token, string? expected)
    {
        Assert.Equal(expected, ScopeChecks.CitedPath(token));
    }

    [Fact]
    public void EvidenceForFilesThatExistIsNotFlagged()
    {
        var root = Directory.CreateTempSubdirectory("tokyows-scope").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "src"));
            File.WriteAllText(Path.Combine(root, "src", "Price.cs"), "class Price;");
            var result = AttemptResult.Error("x") with
            {
                CriterionResults = [new CriterionResult("Discount", true, "See src/Price.cs:3 and (src/Gone.cs)")],
                Evidence = [new EvidenceItem("log", "Run of src/Price.cs", "ok", "Verifier")],
            };

            var finding = ScopeChecks.MissingEvidencePaths(root, result);

            Assert.Equal("Evidence cites files that are not in the working copy: src/Gone.cs.", finding!.Text);
            Assert.Null(ScopeChecks.MissingEvidencePaths(root, result with { CriterionResults = [] }));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
