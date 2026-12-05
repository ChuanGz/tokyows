namespace TokyoWS.Api;

internal sealed record TeamSeat(string Key, string Role, string Assignment);

internal sealed record TeamRoster(long Revision, IReadOnlyList<TeamSeat> Seats)
{
    public const string Schema = """
        CREATE TABLE team_versions (
            revision INTEGER PRIMARY KEY,
            saved_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
        CREATE TABLE team_seats (
            revision INTEGER NOT NULL REFERENCES team_versions (revision),
            position INTEGER NOT NULL,
            key TEXT NOT NULL,
            role TEXT NOT NULL,
            assignment TEXT NOT NULL CHECK (assignment IN ('primary', 'backup')),
            PRIMARY KEY (revision, key));
        """;

    private static readonly TeamRoster Default = new(1, [
        new TeamSeat("analysis", "Analysis", "primary"),
        new TeamSeat("plan", "Plan", "primary"),
        new TeamSeat("implementation", "Implementation", "primary"),
        new TeamSeat("verification", "Verification", "primary"),
        new TeamSeat("feedback", "Feedback", "primary"),
    ]);

    public static TeamRoster Read(StoreSession session)
    {
        var seats = session.Query("""
            SELECT revision, key, role, assignment FROM team_seats
            WHERE revision = (SELECT MAX(revision) FROM team_versions)
            ORDER BY position
            """, row => (Revision: row.GetInt64(0), Seat: new TeamSeat(row.GetString(1), row.GetString(2), row.GetString(3))));
        return seats.Count == 0 ? Default : new TeamRoster(seats[0].Revision, seats.Select(item => item.Seat).ToArray());
    }

    public void Save(StoreSession session)
    {
        session.Execute("INSERT INTO team_versions (revision) VALUES ($revision)", ("$revision", Revision));
        foreach (var (seat, position) in Seats.Select((seat, position) => (seat, position)))
        {
            session.Execute("""
                INSERT INTO team_seats (revision, position, key, role, assignment)
                VALUES ($revision, $position, $key, $role, $assignment)
                """, ("$revision", Revision), ("$position", position), ("$key", seat.Key), ("$role", seat.Role), ("$assignment", seat.Assignment));
        }
    }
}

internal sealed record TeamEdit(long Revision, string? Assignment);

internal static class TeamBoard
{
    public static void MapTeamBoard(this WebApplication app)
    {
        var team = app.Feature("/api/team", "Team");
        team.MapGet("", (WorkbenchStore store) => store.Access(TeamRoster.Read));
        team.MapPut("/{key}", Assign);
    }

    private static IResult Assign(string key, TeamEdit edit, WorkbenchStore store)
    {
        if (edit.Assignment is not ("primary" or "backup"))
        {
            return Results.BadRequest();
        }

        return store.Access<IResult>(session =>
        {
            var team = TeamRoster.Read(session);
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
            updated.Save(session);
            return Results.Ok(updated);
        });
    }
}
