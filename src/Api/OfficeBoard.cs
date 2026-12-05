using TokyoWS.Core;

namespace TokyoWS.Api;

internal static class OfficeBoard
{
    public static void MapOfficeBoard(this WebApplication app)
    {
        app.Feature("/api/office", "Office").MapGet("", (WorkflowRuns runs, WorkbenchStore store) =>
        {
            var recent = runs.Recent(12);
            var team = store.Access(TeamRoster.Read);
            return Results.Ok(new
            {
                stations = team.Seats.Select(seat => Describe(seat, recent)),
            });
        });
    }

    private static object Describe(TeamSeat seat, IReadOnlyList<RunView> recent)
    {
        var run = recent.FirstOrDefault(item => item.Report.Steps is [.., var last] && last.Key == seat.Key);
        var state = run?.Report.State switch
        {
            RunState.AwaitingApproval => "waiting",
            RunState.Stopped => "blocked",
            RunState.Passed => "complete",
            RunState.Rejected => "closed",
            _ => "idle",
        };

        return new { seat.Key, seat.Role, seat.Assignment, state, work = run?.Title };
    }
}
