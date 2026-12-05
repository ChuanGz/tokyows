using TokyoWS.Runtime.Modules.Refinement.Domain;

namespace TokyoWS.Runtime.Modules.Refinement.Tests;

public sealed class RefinementParseTests
{
    [Theory]
    [InlineData("ready")]
    [InlineData("needs-work")]
    [InlineData("not-ready")]
    public void EachVerdictIsAccepted(string verdict)
    {
        var report = RefinementAnalyst.Parse(Json(verdict, "risk"), out var problem);

        Assert.Null(problem);
        Assert.Equal(verdict, report!.Verdict);
        Assert.Equal("risk", Assert.Single(report.Findings).Category);
        Assert.Equal(["Is the discount per line or per order?"], report.QuestionsForPo);
    }

    [Theory]
    [InlineData("maybe", "risk", "verdict 'maybe'")]
    [InlineData("ready", "vibes", "category 'vibes'")]
    public void AnUnknownVerdictOrCategoryIsAProblemNotAReport(string verdict, string category, string expected)
    {
        var report = RefinementAnalyst.Parse(Json(verdict, category), out var problem);

        Assert.Null(report);
        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }

    private static string Json(string verdict, string category) => $$"""
        {"verdict":"{{verdict}}","summary":"Short.","findings":[{"category":"{{category}}","severity":"high","text":"Rounding is unspecified."}],
         "questionsForPo":["Is the discount per line or per order?", " "],"suggestedCriteria":[]}
        """;
}
