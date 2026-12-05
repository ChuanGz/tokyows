using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Pool.Contract;

namespace TokyoWS.Api.Engine;

internal static class PoolEndpoints
{
    public static void MapPoolEndpoints(this WebApplication app)
    {
        var pool = app.Feature("/api/pool", "Pool");

        pool.MapGet("/", async (Database database, IPool store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.ViewAsync(session, cancellationToken));
        });

        pool.MapPut("/", async (SavePoolCommand command, IPool store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.SaveAsync(command, cancellationToken)));

        pool.MapPost("/probe-quota", async (ProbeQuotaCommand? command, IPool store, CancellationToken cancellationToken) =>
            Results.Ok(await store.ProbeQuotaAsync(command ?? new ProbeQuotaCommand(null), cancellationToken)));
    }
}

internal static class VersionHttp
{
    public static IResult ToHttp<T>(VersionResult<T> result)
        where T : class => result.Error switch
        {
            null => Results.Ok(result),
            ControlErrorKind.NotFound => Results.NotFound(result),
            ControlErrorKind.Conflict or ControlErrorKind.NotAllowed => Results.Conflict(result),
            ControlErrorKind.Unavailable => Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.BadRequest(result),
        };
}
