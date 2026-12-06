using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Repositories.Domain;

namespace TokyoWS.Runtime.Modules.Repositories.Tests;

public sealed class RepositoryAdvisorTests : IDisposable
{
    private static readonly UsageRecord Usage = new("call", "claude", "m", null, 1, 1, null, null, 1, null, UsageProvenance.Reported);
    private readonly string scratch = Path.Combine(Path.GetTempPath(), "advisor-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static readonly RepositoryCandidate[] Candidates = [new("web", "/does/not/exist"), new("api", "/does/not/exist")];

    private static RepositoryChoiceRequest Request(AgentProfileSnapshot? agent = null) => new("WORK-1", "  Add a button  ", Candidates, agent);

    private RepositoryAdvisor Advisor(ModelResponse? response, bool withProfile = true) =>
        new(
            new RuntimeOptions { RootDirectory = scratch, TeamJson = "{}", ScratchDirectory = scratch, SandboxRoot = scratch },
            new FakeProfiles(withProfile),
            new FakeModels(response),
            new FakeMetering());

    [Fact]
    public async Task ItReportsAMissingAnalyst()
    {
        var reply = await Advisor(null, withProfile: false).ChooseAsync(Request(), CancellationToken.None);

        Assert.Null(reply.RepositoryKey);
        Assert.Contains("No Analyst", reply.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItPassesTheChosenRepositoryThrough()
    {
        var reply = await Advisor(new ModelResponse(true, """{"repository":" WEB ","reason":" UI work "}""", null, Usage)).ChooseAsync(Request(), CancellationToken.None);

        Assert.Equal("web", reply.RepositoryKey);
        Assert.Equal("UI work", reply.Reason);
        Assert.Null(reply.Error);
        Assert.Single(reply.Usage);
    }

    [Theory]
    [InlineData("""{"repository":"other","reason":"x"}""", "did not pick one")]
    [InlineData("""{"repository":null,"reason":"nothing fits"}""", "none")]
    [InlineData("not json", "schema")]
    public async Task ItRejectsAnswersThatAreNotAConfiguredRepository(string json, string expected)
    {
        var reply = await Advisor(new ModelResponse(true, json, null, Usage)).ChooseAsync(Request(), CancellationToken.None);

        Assert.Null(reply.RepositoryKey);
        Assert.Contains(expected, reply.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItReportsAFailedModelCall()
    {
        var reply = await Advisor(new ModelResponse(false, null, "boom", Usage)).ChooseAsync(Request(), CancellationToken.None);

        Assert.Null(reply.RepositoryKey);
        Assert.Contains("boom", reply.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePromptListsEveryRepositoryAndTheWorkItem()
    {
        var prompt = RepositoryAdvisor.Prompt(Request());

        Assert.Contains("## web", prompt, StringComparison.Ordinal);
        Assert.Contains("## api", prompt, StringComparison.Ordinal);
        Assert.Contains("The folder does not exist.", prompt, StringComparison.Ordinal);
        Assert.Contains("Add a button", prompt, StringComparison.Ordinal);
    }

    private sealed class FakeMetering : IMetering
    {
        public string NextCallRef(string scopeId) => scopeId + "/1";
    }

    private sealed class FakeModels(ModelResponse? response) : IModelGateway
    {
        public Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken) => Task.FromResult(response!);

        public Task<string?> CheckAsync(string provider, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class FakeProfiles(bool available) : IProfiles
    {
        private readonly AgentProfile profile = new("a", "A", RoleKeys.Analyst, "Analyst", "claude", "m", "high", "t", "s", [], new AgentPermissions(AccessMode.ReadOnly, []), [], [], "v1");

        public string TeamVersion => "v1";

        public IReadOnlyList<AgentProfile> All => available ? [profile] : [];

        public AgentProfile? FindByRole(string roleKey) => available ? profile : null;

        public IReadOnlyList<(string Path, string? Content)> ReadMemory(AgentProfile agent) => [];

        public AgentProfile? Resolve(AgentProfileSnapshot? snapshot, string roleKey) => FindByRole(roleKey);
    }
}
