using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Growth.Contract;

namespace TokyoWS.Api.Engine;

internal static class GrowthEndpoints
{
    public static void MapGrowthEndpoints(this WebApplication app)
    {
        var growth = app.Feature("/api/growth", "Growth");

        growth.MapGet("/signals", async (Database database, IGrowth store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.SignalsAsync(session));
        });

        growth.MapGet("/proposals", async (Database database, IGrowth store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.ListAsync(session));
        });

        growth.MapPost("/proposals", async (CreateProposalCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.CreateAsync(command, cancellationToken)));

        growth.MapPost("/proposals/{id}/evaluate", async (string id, ProposalActionCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.EvaluateAsync(id, command, cancellationToken)));

        growth.MapPost("/proposals/{id}/approve", async (string id, ProposalActionCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.ApproveAsync(id, command, cancellationToken)));

        growth.MapPost("/proposals/{id}/reject", async (string id, ProposalActionCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.RejectAsync(id, command, cancellationToken)));

        growth.MapPost("/proposals/{id}/activate", async (string id, ProposalActionCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.ActivateAsync(id, command, cancellationToken)));

        growth.MapPost("/proposals/{id}/rollback", async (string id, ProposalActionCommand command, IGrowth store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.RollbackAsync(id, command, cancellationToken)));
    }
}
