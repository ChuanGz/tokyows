using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Routing.Contract;

namespace TokyoWS.Api.Engine;

internal sealed record RoutePreviewRequest(string RepositoryKey, IReadOnlyList<string>? Paths, string? Text);

internal static class ConnectionsEndpoints
{
    public static void MapConnectionsEndpoints(this WebApplication app)
    {
        var connections = app.Feature("/api/connections", "Connect");

        connections.MapGet("/", async (Database database, IConnections store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.ViewAsync(session));
        });

        connections.MapPost("/{name}/probe", async (string name, IConnections store, CancellationToken cancellationToken) =>
            Results.Ok(await store.ProbeAsync(name, cancellationToken)));

        connections.MapPut("/rules", async (SaveDomainRulesCommand command, IConnections store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.SaveAsync(command, cancellationToken)));

        connections.MapPost("/route", async (RoutePreviewRequest request, Database database, IConnections store, IImpactRouter router, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var rules = await store.CurrentAsync(session);
            var paths = (request.Paths ?? []).Concat(request.Text is null ? [] : router.Citations(request.Text)).ToList();
            return Results.Ok(router.Route(rules.Domains, request.RepositoryKey, paths));
        });
    }
}
