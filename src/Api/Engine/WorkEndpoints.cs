using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Work.Contract;

namespace TokyoWS.Api.Engine;

internal static class WorkEndpoints
{
    public static void MapWorkEndpoints(this WebApplication app)
    {
        var work = app.Feature("/api/work", "Work");

        work.MapGet("/sprints", async (IWork store, CancellationToken cancellationToken) =>
            Results.Ok(await store.SprintsAsync(cancellationToken)));

        work.MapGet("/sprints/{sprintKey}", async (string sprintKey, IWork store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.BoardAsync(sprintKey, cancellationToken)));

        work.MapPost("/refinements", async (RequestRefinementCommand command, IWork store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.RequestRefinementsAsync(command, cancellationToken)));

        work.MapGet("/refinements/{issueKey}", async (string issueKey, Database database, IWork store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.RefinementsAsync(session, issueKey));
        });

        work.MapGet("/drop-plans/{sprintKey}", async (string sprintKey, IWork store, CancellationToken cancellationToken) =>
        {
            var board = await store.BoardAsync(sprintKey, cancellationToken);
            return board.Succeeded ? Results.Ok(board.Value!.Plan) : VersionHttp.ToHttp(board);
        });

        work.MapPut("/drop-plans/{sprintKey}", async (string sprintKey, SaveDropPlanCommand command, IWork store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.SaveDropPlanAsync(sprintKey, command, cancellationToken)));
    }
}
