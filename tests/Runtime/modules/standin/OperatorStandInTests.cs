using TokyoWS.Runtime.Modules.StandIn.Domain;

namespace TokyoWS.Runtime.Modules.StandIn.Tests;

public sealed class OperatorStandInTests
{
    [Fact]
    public void AnAnswerIsTrimmedAndAnUnknownConfidenceCountsAsLow()
    {
        var answer = OperatorStandIn.Parse(
            """{"direction":" Use the local feed. ","choice":"","rationale":"r","sources":["KB-1"," "],"confidence":"sure","needsOperator":false,"operatorQuestion":null}""",
            out var problem);

        Assert.Null(problem);
        Assert.Equal("Use the local feed.", answer!.Direction);
        Assert.Null(answer.Choice);
        Assert.Equal(["KB-1"], answer.Sources);
        Assert.Equal("low", answer.Confidence);
    }

    [Fact]
    public void AnAnswerWithoutDirectionIsAProblem()
    {
        Assert.Null(OperatorStandIn.Parse("""{"direction":"","needsOperator":false}""", out var problem));
        Assert.NotNull(problem);
    }
}
