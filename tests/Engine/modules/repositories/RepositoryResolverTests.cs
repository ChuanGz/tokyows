using Microsoft.Extensions.DependencyInjection;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Repositories.Contract;
using TokyoWS.Engine.Modules.Repositories.Domain;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Repositories.Tests;

public sealed class RepositoryResolverTests
{
    private static readonly WorkItem Storefront = new(new WorkReference("github", "ECOM-03"), "Checkout page", "Angular checkout screen.", null, new Dictionary<string, string>(), []);

    [Fact]
    public async Task TheAnalystChoosesAmongSeveralRepositoriesAndTheChoiceIsRemembered()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var advisor = new FakeAdvisor(new RepositoryChoiceReply("web", "The work item is an Angular screen.", null, []));
        var resolver = Create(engine, advisor);

        var first = await resolver.ResolveAsync(Storefront, null, CancellationToken.None);
        var second = await resolver.ResolveAsync(Storefront, null, CancellationToken.None);

        Assert.Equal(("web", AssignmentOrigins.Agent), (first.RepositoryKey, first.Origin));
        Assert.Equal(("web", AssignmentOrigins.Remembered), (second.RepositoryKey, second.Origin));
        Assert.Single(advisor.Requests);
        Assert.Equal(["repo", "web"], advisor.Requests[0].Candidates.Select(candidate => candidate.Key));
        var stored = await engine.ReadAsync(resolver.ListAsync);
        Assert.Equal("The work item is an Angular screen.", Assert.Single(stored).Reason);
    }

    [Fact]
    public async Task TheOperatorChoiceWinsAndReplacesTheAgentChoice()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var resolver = Create(engine, new FakeAdvisor(new RepositoryChoiceReply("web", "Angular.", null, [])));
        await resolver.ResolveAsync(Storefront, null, CancellationToken.None);

        var chosen = await resolver.ResolveAsync(Storefront, "REPO", CancellationToken.None);
        var later = await resolver.ResolveAsync(Storefront, null, CancellationToken.None);
        var unknown = await resolver.ResolveAsync(Storefront, "mobile", CancellationToken.None);

        Assert.Equal(("repo", AssignmentOrigins.Operator), (chosen.RepositoryKey, chosen.Origin));
        Assert.Equal("repo", later.RepositoryKey);
        Assert.Null(unknown.RepositoryKey);
    }

    [Fact]
    public async Task AFailedChoiceAsksTheOperatorAndIsNotRemembered()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var resolver = Create(engine, new FakeAdvisor(new RepositoryChoiceReply(null, string.Empty, "No answer.", [])));

        var result = await resolver.ResolveAsync(Storefront, null, CancellationToken.None);

        Assert.Null(result.RepositoryKey);
        Assert.Contains("Choose the repository", result.Reason, StringComparison.Ordinal);
        Assert.Empty(await engine.ReadAsync(resolver.ListAsync));
    }

    [Fact]
    public async Task TheConfiguredDefaultRepositoryIsUsedWithoutAskingTheAnalyst()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var advisor = new FakeAdvisor(new RepositoryChoiceReply("web", "Angular.", null, []));
        var resolver = Create(engine, advisor, new Dictionary<string, string> { ["github"] = "repo" });

        var result = await resolver.ResolveAsync(Storefront, null, CancellationToken.None);

        Assert.Equal(("repo", AssignmentOrigins.Default), (result.RepositoryKey, result.Origin));
        Assert.Empty(advisor.Requests);
    }

    private static RepositoryResolver Create(EngineHarness engine, IRepositoryAdvisor advisor, Dictionary<string, string>? defaults = null) =>
        ActivatorUtilities.CreateInstance<RepositoryResolver>(
            engine.Services,
            advisor,
            new EngineOptions { DatabasePath = engine.Get<Database>().Path, FlowJson = "{}", OperatorName = string.Empty, OperatorRole = "Operator", RepositoryBySource = defaults ?? [] });

    private sealed class FakeAdvisor(RepositoryChoiceReply reply) : IRepositoryAdvisor
    {
        public List<RepositoryChoiceRequest> Requests { get; } = [];

        public Task<RepositoryChoiceReply> ChooseAsync(RepositoryChoiceRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(reply);
        }
    }
}
