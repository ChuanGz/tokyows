using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record GrowthEvidence(Guid RunId, Guid AttemptId, string Title, string Evidence);

internal sealed record GrowthProposal(Guid Id, GrowthEvidence Source, string Change, bool? Accepted);

internal sealed record ProposalDraft(Guid RunId, string? Change);

internal sealed record ProposalReview(bool? Accepted);

internal static class GrowthBoard
{
    public static void MapGrowthBoard(this WebApplication app)
    {
        var growth = app.Feature("/api/growth", "Growth");
        growth.MapGet("", (WorkflowRuns runs, DataFiles files) =>
        {
            var sources = runs.Recent().Select(Evidence).OfType<GrowthEvidence>().ToArray();
            var proposals = files.Access(() => files.List<GrowthProposal>("growth", 50));
            return Results.Ok(new { sources, proposals });
        });
        growth.MapPost("/proposals", Propose);
        growth.MapPost("/proposals/{id:guid}/decision", Review);
    }

    private static IResult Propose(ProposalDraft draft, WorkflowRuns runs, DataFiles files)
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

        return files.Access<IResult>(() =>
        {
            var key = source.AttemptId.ToString("N");
            var saved = files.Read<GrowthProposal>("growth", key);
            if (saved is not null)
            {
                return saved.Change == change ? Results.Ok(saved) : Results.Conflict();
            }

            var proposal = new GrowthProposal(source.AttemptId, source, change, null);
            files.Save("growth", key, proposal);
            return Results.Ok(proposal);
        });
    }

    private static IResult Review(Guid id, ProposalReview review, DataFiles files)
    {
        if (review.Accepted is not { } accepted)
        {
            return Results.BadRequest();
        }

        return files.Access<IResult>(() =>
        {
            var key = id.ToString("N");
            var proposal = files.Read<GrowthProposal>("growth", key);
            if (proposal is null)
            {
                return Results.NotFound();
            }

            if (proposal.Accepted is { } previous)
            {
                return previous == accepted ? Results.Ok(proposal) : Results.Conflict();
            }

            var updated = proposal with { Accepted = accepted };
            files.Save("growth", key, updated);
            return Results.Ok(updated);
        });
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
