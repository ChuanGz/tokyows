using TokyoWS.Runtime.Modules.Evaluation.Domain;

namespace TokyoWS.Runtime.Modules.Evaluation.Tests;

public sealed class ProposalJudgeParseTests
{
    [Fact]
    public void ScoresForEveryRubricItemAreAccepted()
    {
        var result = ProposalJudge.Parse("""{"verdict":"better","beforeScores":[2,3],"afterScores":[4,3],"rationale":"Fixes the cause.","risks":["Longer prompt"," "]}""", 2, out var problem);

        Assert.Null(problem);
        Assert.Equal([4, 3], result!.AfterScores);
        Assert.Equal(["Longer prompt"], result.Risks);
    }

    [Theory]
    [InlineData("""{"verdict":"great","beforeScores":[2,3],"afterScores":[4,3],"rationale":"","risks":[]}""", "verdict 'great'")]
    [InlineData("""{"verdict":"better","beforeScores":[2],"afterScores":[4,3],"rationale":"","risks":[]}""", "each of the 2 rubric items")]
    [InlineData("""{"verdict":"better","beforeScores":[2,3],"afterScores":[9,3],"rationale":"","risks":[]}""", "from 1 to 5")]
    public void AReplyThatDoesNotFitTheRubricIsAProblem(string json, string expected)
    {
        Assert.Null(ProposalJudge.Parse(json, 2, out var problem));
        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }
}
