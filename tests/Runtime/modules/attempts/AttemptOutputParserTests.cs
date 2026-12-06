using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Attempts.Domain;

namespace TokyoWS.Runtime.Modules.Attempts.Tests;

public sealed class AttemptOutputParserTests
{
    [Fact]
    public void AFailedAttemptKeepsItsTraceDiagnosisAndRequestType()
    {
        const string json = """
            {
              "status": "failed",
              "summary": "Totals are off by 0.05.",
              "trace": [{ "step": "Added DiscountRule", "approach": "decimal math in PriceCalculator", "blocker": "Rounding differs", "diagnosis": "VAT rounded first", "evidence": "test log" }],
              "diagnosis": { "known": true, "cause": "Rounding order", "rootStage": "Design", "confident": "the order", "unsure": null },
              "requestType": "proposal_decision",
              "proposal": "Round once after VAT.",
              "unresolvedQuestion": "Is one rounding point acceptable?"
            }
            """;

        var (result, error) = AttemptOutputParser.Parse(json, "Kai · .NET Backend Engineer");

        Assert.Null(error);
        Assert.Equal(AttemptStatus.Failed, result!.Status);
        Assert.Equal("decimal math in PriceCalculator", Assert.Single(result.Trace).Approach);
        Assert.Equal("design", result.Diagnosis!.RootStageKey);
        Assert.Equal(RequestType.ProposalDecision, result.RequestType);
        Assert.Equal("Round once after VAT.", result.Proposal);
    }

    [Fact]
    public void AffectedAreasAreNormalised()
    {
        var (result, _) = AttemptOutputParser.Parse("""{ "status": "completed", "affectedAreas": ["Backend", "backend", " ", "Frontend"] }""", "Rei · Architect");

        Assert.Equal(["backend", "frontend"], result!.AffectedAreas);
    }

    [Fact]
    public void PermissionRequestsKeepOnlyKnownKindsWithAValue()
    {
        var (result, _) = AttemptOutputParser.Parse(
            """{ "status": "failed", "permissionRequests": [{ "kind": "command", "value": " npm ci ", "reason": "Restore packages." }, { "kind": "network", "value": "x", "reason": "y" }, { "kind": "directory", "value": "", "reason": "z" }] }""",
            "Aoi · React");

        var need = Assert.Single(result!.PermissionNeeds);
        Assert.Equal(new PermissionNeed(PermissionKinds.Command, "npm ci", "Restore packages."), need);
    }

    [Fact]
    public void PlannedFilesUseForwardSlashesWithoutBlanksOrRepeats()
    {
        var (result, _) = AttemptOutputParser.Parse(
            """{ "status": "completed", "plannedFiles": [" src\\Api\\Orders.cs ", "", "src/Api/Orders.cs", "src/web/"] }""",
            "Mei · Architect");

        Assert.Equal(["src/Api/Orders.cs", "src/web/"], result!.PlannedFiles);
    }

    [Theory]
    [InlineData("""{ "status": "needs_decision" }""", "no decision")]
    [InlineData("""{ "status": "maybe" }""", "Unknown status")]
    [InlineData("not json", "not valid JSON")]
    public void OutputThatBreaksTheSchemaIsRejectedWithAReason(string json, string reason)
    {
        var (result, error) = AttemptOutputParser.Parse(json, "Ren · Analyst");

        Assert.Null(result);
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }
}
