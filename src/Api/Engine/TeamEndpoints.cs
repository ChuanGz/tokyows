using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Api.Engine;

internal static class TeamEndpoints
{
    public static void MapTeamEndpoints(this WebApplication app)
    {
        var team = app.Feature("/api/team", "Team", "Office");

        team.MapGet("/", async (Database database, IAgents agents, IProviderPool providers, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var view = await agents.ViewAsync(session);
            var problems = view.Problems.Select(problem => new RuntimeProblem("team", problem)).ToList();
            problems.AddRange(await UnavailableProvidersAsync(view.Current, providers, cancellationToken));
            return Results.Ok(new
            {
                Agents = view.Current.Agents.Select(agent => agent.ToDescriptor()),
                Problems = problems,
                view.Current,
                view.History,
            });
        });

        team.MapPut("/", async (SaveTeamCommand command, IAgents agents, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await agents.SaveAsync(command, cancellationToken)));
    }

    public static async Task<IReadOnlyList<RuntimeProblem>> UnavailableProvidersAsync(TeamVersion team, IProviderPool providers, CancellationToken cancellationToken)
    {
        var problems = new List<RuntimeProblem>();
        foreach (var provider in team.Agents.Select(agent => agent.Provider).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var status = await providers.CheckAsync(provider, cancellationToken);
            if (!status.Available)
            {
                var users = string.Join(", ", team.Agents.Where(agent => string.Equals(agent.Provider, provider, StringComparison.OrdinalIgnoreCase)).Select(agent => agent.Label));
                problems.Add(new RuntimeProblem(users, status.Reason ?? $"Provider '{provider}' is unavailable."));
            }
        }

        return problems;
    }
}
