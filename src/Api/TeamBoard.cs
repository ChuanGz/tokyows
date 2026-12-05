namespace TokyoWS.Api;

internal sealed record TeamSeat(string Key, string Role, string Assignment);

internal sealed record TeamRoster(long Revision, IReadOnlyList<TeamSeat> Seats)
{
    public static TeamRoster Read(DataFiles files) => files.Read<TeamRoster>("team", "active") ?? new TeamRoster(1, [
        new TeamSeat("analysis", "Analysis", "primary"),
        new TeamSeat("plan", "Plan", "primary"),
        new TeamSeat("implementation", "Implementation", "primary"),
        new TeamSeat("verification", "Verification", "primary"),
        new TeamSeat("feedback", "Feedback", "primary"),
    ]);
}

internal sealed record TeamEdit(long Revision, string? Assignment);

internal static class TeamBoard
{
    public static void MapTeamBoard(this WebApplication app)
    {
        var team = app.Feature("/api/team", "Team");
        team.MapGet("", (DataFiles files) => files.Access(() => TeamRoster.Read(files)));
        team.MapPut("/{key}", Assign);
    }

    private static IResult Assign(string key, TeamEdit edit, DataFiles files)
    {
        if (edit.Assignment is not ("primary" or "backup"))
        {
            return Results.BadRequest();
        }

        return files.Access<IResult>(() =>
        {
            var team = TeamRoster.Read(files);
            if (edit.Revision != team.Revision)
            {
                return Results.Conflict();
            }

            var seat = team.Seats.FirstOrDefault(candidate => candidate.Key == key);
            if (seat is null)
            {
                return Results.NotFound();
            }

            if (seat.Assignment == edit.Assignment)
            {
                return Results.Ok(team);
            }

            var updated = new TeamRoster(team.Revision + 1,
                team.Seats.Select(candidate => candidate.Key == key ? candidate with { Assignment = edit.Assignment } : candidate).ToArray());
            files.Save("team", "active", updated);
            return Results.Ok(updated);
        });
    }
}
