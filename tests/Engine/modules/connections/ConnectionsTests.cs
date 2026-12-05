using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Connections.Domain;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Engine.Tests;

namespace TokyoWS.Engine.Modules.Connections.Tests;

public sealed class ConnectionsTests
{
    private static readonly DomainRule Api = new("pricing-api", "Pricing API", ["repo"], [@"^src/Pricing/.*\.cs$"], ["Version the price contract when a field changes."], ["pricing-ui"]);
    private static readonly DomainRule Ui = new("pricing-ui", "Pricing screens", ["web"], ["^src/pricing/"], ["Update the price form for every new API field."], []);

    [Theory]
    [InlineData("../secrets/.*", "outside the repository")]
    [InlineData(@"src/..\\etc", "outside the repository")]
    [InlineData("/etc/passwd", "absolute")]
    [InlineData(@"C:\\Windows\\.*", "absolute")]
    [InlineData("src/(unclosed", "not a valid regular expression")]
    public void UnsafeOrBrokenPathPatternsAreRejected(string pattern, string reason)
    {
        Assert.Contains(reason, DomainRulesValidator.PatternProblem(pattern), StringComparison.Ordinal);
    }

    [Fact]
    public void OrdinaryPatternsAndRelationshipsAreAcceptedAndUnknownOnesAreNamed()
    {
        Assert.Null(DomainRulesValidator.PatternProblem(@"^goal-tracker-api/src/.*\.cs$"));

        var problems = DomainRulesValidator.Validate([Api with { Relationships = ["billing"] }, Ui with { Repositories = ["mobile"] }], ["repo", "web"]);

        Assert.Contains(problems, problem => problem.Contains("related domain 'billing' does not exist", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Contains("repository 'mobile' is not configured", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RulesAreVersionedStaleSavesConflictAndTokensAreNeverStored()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var connections = engine.Get<IConnections>();

        var saved = await connections.SaveAsync(new SaveDomainRulesCommand("r1", 1, "Pricing", [Api, Ui]), CancellationToken.None);
        var stale = await connections.SaveAsync(new SaveDomainRulesCommand("r2", 1, null, [Api with { Relationships = [] }]), CancellationToken.None);
        var leaked = await connections.SaveAsync(new SaveDomainRulesCommand("r3", 2, null, [Ui with { Checklist = [$"Use token {FakeProbe.Secret}"] }]), CancellationToken.None);

        Assert.True(saved.Succeeded, saved.Message);
        Assert.Equal(2, saved.Value!.Version);
        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
        Assert.Equal(ControlErrorKind.Invalid, leaked.Error);
        Assert.DoesNotContain(FakeProbe.Secret, leaked.Message, StringComparison.Ordinal);

        var stored = await engine.ReadAsync(session => session.QueryAsync("SELECT profile_json FROM connection_versions UNION ALL SELECT result FROM command_receipts", reader => reader.GetString(0)));
        Assert.DoesNotContain(stored, row => row.Contains(FakeProbe.Secret, StringComparison.Ordinal));
        Assert.Equal(2, (await engine.ReadAsync(connections.ViewAsync)).Rules.Version);
    }

    [Fact]
    public async Task AnAttemptGetsTheChecklistsOfTheDomainsItsWorkTouchesAndOfRelatedRepositories()
    {
        await using var engine = await EngineHarness.CreateAsync();
        await engine.Get<IConnections>().SaveAsync(new SaveDomainRulesCommand("r1", 1, null, [Api with { Paths = [] }, Ui]), CancellationToken.None);
        var runId = await engine.StartAsync();

        var request = await engine.ReadAsync(async session =>
        {
            var run = (await engine.Get<IRuns>().GetAsync(session, runId))!;
            var attempt = (await engine.Get<StageStore>().AttemptsAsync(session, runId))[0];
            var stage = engine.Get<IFlows>().ForVersion(run.FlowVersion).Stages.Single(candidate => candidate.Key == attempt.StageKey);
            return await engine.Get<ContextAssembler>().BuildAsync(session, run, stage, attempt);
        });

        var section = Assert.Single(request.Context, section => section.Title.StartsWith("Domain rules that apply", StringComparison.Ordinal));
        Assert.Contains("Pricing API (covers the whole repository 'repo')", section.Body, StringComparison.Ordinal);
        Assert.Contains("Pricing screens (related to Pricing API) — repositories: web", section.Body, StringComparison.Ordinal);
        Assert.Contains("- [ ] Update the price form for every new API field.", section.Body, StringComparison.Ordinal);
    }
}
