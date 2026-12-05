using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record GrowthEvidence(Guid RunId, Guid AttemptId, string Title, string Evidence);

internal sealed record GrowthProposal(Guid Id, GrowthEvidence Source, string Change, bool? Accepted);

internal sealed record ProposalDraft(Guid RunId, string? Change);

internal sealed record ProposalReview(bool? Accepted);

internal static class GrowthBoard
{
    public const string Schema = """
        CREATE TABLE growth_proposals (
            attempt_id TEXT PRIMARY KEY REFERENCES run_events (attempt_id),
            run_id TEXT NOT NULL REFERENCES runs (id),
            title TEXT NOT NULL,
            evidence TEXT NOT NULL,
            change TEXT NOT NULL,
            accepted INTEGER NULL,
            updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
        CREATE INDEX growth_by_update ON growth_proposals (updated_at DESC, attempt_id);
        """;

    private const string Columns = "SELECT attempt_id, run_id, title, evidence, change, accepted FROM growth_proposals";

    public static void MapGrowthBoard(this WebApplication app)
    {
        var growth = app.Feature("/api/growth", "Growth");
        growth.MapGet("", (WorkflowRuns runs, WorkbenchStore store) =>
        {
            var sources = runs.Recent().Select(Evidence).OfType<GrowthEvidence>().ToArray();
            var proposals = store.Access(session => session.Query(Columns + " ORDER BY updated_at DESC, attempt_id LIMIT 50", Read));
            return Results.Ok(new { sources, proposals });
        });
        growth.MapPost("/proposals", Propose);
        growth.MapPost("/proposals/{id:guid}/decision", Review);
    }

    private static IResult Propose(ProposalDraft draft, WorkflowRuns runs, WorkbenchStore store)
    {
        var change = draft.Change?.Trim();
        if (string.IsNullOrEmpty(change) || change.Length > 300)
        {
            return Results.BadRequest();
        }

        var source = Evidence(runs.Find(draft.RunId));
        if (source is null)
        {
            return Results.NotFound();
        }

        return store.Access<IResult>(session =>
        {
            var saved = Find(session, source.AttemptId);
            if (saved is not null)
            {
                return saved.Change == change ? Results.Ok(saved) : Results.Conflict();
            }

            var proposal = new GrowthProposal(source.AttemptId, source, change, null);
            session.Execute("""
                INSERT INTO growth_proposals (attempt_id, run_id, title, evidence, change)
                VALUES ($attempt, $run, $title, $evidence, $change)
                """,
                ("$attempt", StoreSession.Key(source.AttemptId)),
                ("$run", StoreSession.Key(source.RunId)),
                ("$title", source.Title),
                ("$evidence", source.Evidence),
                ("$change", change));
            return Results.Ok(proposal);
        });
    }

    private static IResult Review(Guid id, ProposalReview review, WorkbenchStore store)
    {
        if (review.Accepted is not { } accepted)
        {
            return Results.BadRequest();
        }

        return store.Access<IResult>(session =>
        {
            var proposal = Find(session, id);
            if (proposal is null)
            {
                return Results.NotFound();
            }

            if (proposal.Accepted is { } previous)
            {
                return previous == accepted ? Results.Ok(proposal) : Results.Conflict();
            }

            var updated = proposal with { Accepted = accepted };
            session.Execute("""
                UPDATE growth_proposals SET accepted = $accepted, updated_at = CURRENT_TIMESTAMP
                WHERE attempt_id = $attempt
                """, ("$accepted", accepted), ("$attempt", StoreSession.Key(id)));
            return Results.Ok(updated);
        });
    }

    private static GrowthProposal? Find(StoreSession session, Guid attempt) =>
        session.Find(Columns + " WHERE attempt_id = $attempt", Read, ("$attempt", StoreSession.Key(attempt)));

    private static GrowthProposal Read(Microsoft.Data.Sqlite.SqliteDataReader row)
    {
        var attempt = Guid.Parse(row.GetString(0));
        var source = new GrowthEvidence(Guid.Parse(row.GetString(1)), attempt, row.GetString(2), row.GetString(3));
        return new GrowthProposal(attempt, source, row.GetString(4), row.IsDBNull(5) ? null : row.GetBoolean(5));
    }

    private static GrowthEvidence? Evidence(RunView? run)
    {
        if (run?.Report.State != RunState.Stopped)
        {
            return null;
        }

        var failure = run.Timeline.LastOrDefault(item => item.Kind == "failed");
        return failure?.AttemptId is { } attempt ? new GrowthEvidence(run.Id, attempt, run.Title, failure.Detail) : null;
    }
}
