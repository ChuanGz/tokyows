using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Permissions.Contract;

namespace TokyoWS.Api.Engine;

internal static class PermissionEndpoints
{
    public static void MapPermissionEndpoints(this WebApplication app)
    {
        var permissions = app.Feature("/api/permissions", "Runs", "Team");

        permissions.MapGet("/", async (string? runId, Database database, IPermissions store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(new { Permissions = await store.ListAsync(session, string.IsNullOrWhiteSpace(runId) ? null : runId) });
        });

        permissions.MapGet("/audit", async (Database database, IPermissions store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.AuditAsync(session));
        });

        permissions.MapPost("/", async (GrantPermissionCommand command, IPermissions store, CancellationToken cancellationToken) =>
            ToHttp(await store.GrantAsync(command, cancellationToken)));

        permissions.MapPost("/{permissionId}/decide", async (string permissionId, DecidePermissionCommand command, IPermissions store, CancellationToken cancellationToken) =>
            ToHttp(await store.DecideAsync(permissionId, command, cancellationToken)));

        permissions.MapPost("/{permissionId}/revoke", async (string permissionId, RevokePermissionCommand command, IPermissions store, CancellationToken cancellationToken) =>
            ToHttp(await store.RevokeAsync(permissionId, command, cancellationToken)));
    }

    private static IResult ToHttp(PermissionResult result) => result.Error switch
    {
        null => Results.Ok(result),
        PermissionErrorKind.NotFound => Results.NotFound(result),
        PermissionErrorKind.Conflict => Results.Conflict(result),
        _ => Results.BadRequest(result),
    };
}
