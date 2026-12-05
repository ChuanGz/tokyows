using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Pool.Tests;

public sealed class PoolTests
{
    [Fact]
    public async Task Version1IsSeededWithEveryRuntimeProviderAndTheModelsTheTeamUses()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var current = await engine.ReadAsync(session => engine.Get<IPool>().CurrentAsync(session));

        Assert.Equal(1, current.Version);
        Assert.Equal(["claude", "codex", "gemini", "scripted"], current.Catalog.Providers.Select(provider => provider.Name).Order());
        var scripted = current.Catalog.Find("scripted")!;
        Assert.True(scripted.Enabled);
        Assert.Contains("claude-sonnet-5-5", scripted.Models);
        Assert.Null(current.Catalog.Check("scripted", "claude-sonnet-5-5", "medium"));
    }

    [Fact]
    public async Task ASaveWritesANewVersionAndARepeatedRequestReturnsTheSameResult()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var pool = engine.Get<IPool>();
        var current = await engine.ReadAsync(pool.CurrentAsync);
        var catalog = WithModel(current.Catalog, "claude", "claude-opus-5-5-preview");

        var first = await pool.SaveAsync(new SavePoolCommand("pool-1", 1, catalog), CancellationToken.None);
        var repeat = await pool.SaveAsync(new SavePoolCommand("pool-1", 1, catalog), CancellationToken.None);

        Assert.True(first.Succeeded, first.Message);
        Assert.Equal(2, first.Value!.Version);
        Assert.Equal(2, repeat.Value!.Version);
        Assert.Equal(2, (await engine.ReadAsync(pool.CurrentAsync)).Version);
        Assert.Equal(1, (await engine.ReadAsync(session => session.ScalarAsync<long>("SELECT version FROM pool_versions WHERE version = 1"))));
    }

    [Fact]
    public async Task AStaleExpectedVersionIsAConflict()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var pool = engine.Get<IPool>();
        var catalog = (await engine.ReadAsync(pool.CurrentAsync)).Catalog;
        Assert.True((await pool.SaveAsync(new SavePoolCommand("a", 1, catalog), CancellationToken.None)).Succeeded);

        var stale = await pool.SaveAsync(new SavePoolCommand("b", 1, catalog), CancellationToken.None);

        Assert.False(stale.Succeeded);
        Assert.Equal(ControlErrorKind.Conflict, stale.Error);
    }

    [Fact]
    public async Task UnknownProvidersAndEnabledProvidersWithoutModelsAreRejected()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var catalog = new PoolCatalog([new PoolProvider("openrouter", true, ["x"], ["low"]), new PoolProvider("claude", true, [], ["low"])]);

        var result = await engine.Get<IPool>().SaveAsync(new SavePoolCommand("bad", 1, catalog), CancellationToken.None);

        Assert.Equal(ControlErrorKind.Invalid, result.Error);
        Assert.Contains(result.Problems, problem => problem.Contains("'openrouter' is not supported", StringComparison.Ordinal));
        Assert.Contains(result.Problems, problem => problem.Contains("'claude' is enabled but lists no model", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AQuotaProbeWithoutAConfiguredCommandIsStoredAsUnavailable()
    {
        await using var engine = await EngineHarness.CreateAsync();

        var readings = await engine.Get<IPool>().ProbeQuotaAsync(new ProbeQuotaCommand("claude"), CancellationToken.None);
        var view = await engine.ReadAsync(session => engine.Get<IPool>().ViewAsync(session, CancellationToken.None));

        var reading = Assert.Single(readings);
        Assert.Equal(UsageProvenance.Unavailable, reading.Provenance);
        Assert.Null(reading.FiveHour);
        Assert.Contains(view.Quotas, quota => quota.Provider == "claude" && quota.Provenance == UsageProvenance.Unavailable);
    }

    private static PoolCatalog WithModel(PoolCatalog catalog, string provider, string model) => new(
        catalog.Providers.Select(entry => entry.Name == provider ? entry with { Models = [.. entry.Models, model] } : entry).ToList());
}
