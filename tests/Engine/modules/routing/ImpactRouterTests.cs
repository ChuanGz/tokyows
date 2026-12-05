using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Routing.Domain;

namespace TokyoWS.Engine.Modules.Routing.Tests;

public sealed class ImpactRouterTests
{
    private static readonly IReadOnlyList<DomainRule> Domains =
    [
        new("contracts-api", "Contracts API", ["goal-tracker"], [@"^goal-tracker-api/src/Contracts/.*\.cs$"], ["Keep the DTO and its TypeScript type in step."], ["contracts-ui"]),
        new("contracts-ui", "Contracts screens", ["goal-tracker"], ["^goal-tracker-web/src/contracts/.*\\.tsx?$"], ["Handle the new field in the form and the list."], []),
        new("invoicing", "Invoicing", ["goal-tracker"], ["^goal-tracker-api/src/Invoicing/"], ["Recalculate totals."], []),
        new("sample", "Sample", ["sample-dotnet"], [], ["Run the sample tests."], []),
    ];

    private readonly ImpactRouter router = new();

    [Fact]
    public void ABackendChangeRoutesToItsDomainAndTheRelatedFrontendDomain()
    {
        const string diff = """
            diff --git a/goal-tracker-api/src/Contracts/ContractDto.cs b/goal-tracker-api/src/Contracts/ContractDto.cs
            index 1..2 100644
            --- a/goal-tracker-api/src/Contracts/ContractDto.cs
            +++ b/goal-tracker-api/src/Contracts/ContractDto.cs
            """;

        var route = router.Route(Domains, "goal-tracker", router.PathsInDiff(diff));

        Assert.Equal(["contracts-api", "contracts-ui"], route.Domains.Select(domain => domain.Key));
        Assert.False(route.Domains[0].Related);
        Assert.Equal("touches goal-tracker-api/src/Contracts/ContractDto.cs", route.Domains[0].Reason);
        Assert.True(route.Domains[1].Related);
        Assert.Equal("related to Contracts API", route.Domains[1].Reason);
    }

    [Fact]
    public void CitedPathsRouteTooAndOtherRepositoriesAreIgnored()
    {
        var cited = router.Citations("The fix belongs in `goal-tracker-api\\src\\Invoicing\\Totals.cs` and goal-tracker-web/src/contracts/List.tsx:42; see https://wiki.example/a/b.html.");

        var route = router.Route(Domains, "goal-tracker", cited);

        Assert.Contains("goal-tracker-web/src/contracts/List.tsx", cited);
        Assert.Equal(["contracts-ui", "invoicing"], route.Domains.Select(domain => domain.Key).Order());
        Assert.DoesNotContain(route.Domains, domain => domain.Key == "sample");
    }

    [Fact]
    public void ADomainWithoutPathsCoversItsWholeRepository()
    {
        var route = router.Route(Domains, "sample-dotnet", []);

        Assert.Equal("sample", Assert.Single(route.Domains).Key);
    }
}
