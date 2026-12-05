using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.StandIn.Contract;

namespace TokyoWS.Api.Engine;

internal static class StandInEndpoints
{
    public static void MapStandInEndpoints(this WebApplication app)
    {
        app.Feature("/api/standin", "Runs").MapGet("/answers", async (string? runId, Database database, IStandIn standIn, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var answers = string.IsNullOrWhiteSpace(runId) ? await standIn.RecentAsync(session, 50) : await standIn.ForRunAsync(session, runId);
            return Results.Ok(new { enabled = standIn.Enabled, label = standIn.Label, answers });
        });
    }
}
