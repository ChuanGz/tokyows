using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Tests;

public sealed class ProseTests
{
    [Theory]
    [InlineData("Ship it", "Ship it.")]
    [InlineData("Ship it.", "Ship it.")]
    [InlineData("  Ship it?  ", "Ship it?")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void FreeTextEndsWithExactlyOneClosingMark(string? text, string expected) =>
        Assert.Equal(expected, Prose.Sentence(text));
}
