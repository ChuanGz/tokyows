using TokyoWS.Connectors.GitHub.Mapping;

namespace TokyoWS.Connectors.GitHub.Tests;

public sealed class GitHubMappingTests
{
    [Theory]
    [InlineData("ECOM-01: Login page", "ECOM-01", "Login page")]
    [InlineData("ECOM-01 — Login page", "ECOM-01", "Login page")]
    [InlineData("ECOM-01 - Login page", "ECOM-01", "Login page")]
    [InlineData("AB2-17 Login page", "AB2-17", "Login page")]
    [InlineData("Login page", null, "Login page")]
    [InlineData("ecom-01: Login page", null, "ecom-01: Login page")]
    [InlineData("E-01: one letter project", null, "E-01: one letter project")]
    public void ATitleKeyPrefixIsSplitFromTheTitle(string title, string? key, string remainder)
    {
        Assert.Equal((key, remainder), GitHubMapping.SplitTitle(title));
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("#12", 12)]
    [InlineData("GH-12", 12)]
    [InlineData("gh-12", 12)]
    public void NumbersAreAcceptedInEveryForm(string key, int expected)
    {
        Assert.True(GitHubMapping.TryParseNumber(key, out var number));
        Assert.Equal(expected, number);
    }

    [Theory]
    [InlineData("ECOM-01")]
    [InlineData("0")]
    [InlineData("#-3")]
    [InlineData("twelve")]
    public void NonNumbersAreNotTreatedAsNumbers(string key)
    {
        Assert.False(GitHubMapping.TryParseNumber(key, out _));
    }

    [Theory]
    [InlineData("Blocked by: #3, #4", new[] { "ECOM-03", "GH-4" })]
    [InlineData("Blocked by: ECOM-01", new[] { "ECOM-01" })]
    [InlineData("Intro\n\n**Blocked by:** #3 (ECOM-03), #9 (ECOM-09)\n\nMore", new[] { "ECOM-03", "ECOM-09" })]
    [InlineData("Nothing blocks this, not even #3.", new string[0])]
    public void BlockersAreReadFromTheBodyAndResolvedToKeys(string body, string[] expected)
    {
        var keys = new Dictionary<int, string> { [3] = "ECOM-03", [5] = "ECOM-05" };

        Assert.Equal(expected, GitHubMapping.BlockedBy(body, "ECOM-05", keys));
    }

    [Fact]
    public void AnIssueDoesNotBlockItself()
    {
        Assert.Empty(GitHubMapping.BlockedBy("Blocked by: #5, ECOM-05", "ECOM-05", new Dictionary<int, string> { [5] = "ECOM-05" }));
    }

    [Theory]
    [InlineData("type:", "Story", "type:story")]
    [InlineData("status:", "In Progress", "status:in-progress")]
    [InlineData("status:", " To Do ", "status:to-do")]
    public void LabelNamesAreLowercaseAndHyphenated(string prefix, string value, string expected)
    {
        Assert.Equal(expected, GitHubMapping.LabelName(prefix, value));
    }
}
