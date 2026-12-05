using TokyoWS.Engine.Modules.Growth.Contract;

namespace TokyoWS.Engine.Modules.Growth.Domain;

public static class ReplayEvaluator
{
    public static ReplaySummary Summarize(IReadOnlyList<ReplayCaseResult> cases)
    {
        if (cases.Count == 0)
        {
            return new ReplaySummary(0, 0, 0, 0, 0, 0, 0, "same");
        }

        var improved = 0;
        var regressed = 0;
        var unchanged = 0;
        var passedBefore = 0;
        var passedAfter = 0;
        long netTokenDelta = 0;

        foreach (var item in cases)
        {
            if (item.BaselinePassed)
            {
                passedBefore++;
            }

            if (item.CandidatePassed)
            {
                passedAfter++;
            }

            netTokenDelta += item.TokenDelta;

            var becameBetter = (!item.BaselinePassed && item.CandidatePassed)
                || (item.BaselinePassed && item.CandidatePassed && item.CandidateReworks < item.BaselineReworks);
            var becameWorse = (item.BaselinePassed && !item.CandidatePassed)
                || (item.CandidateReworks > item.BaselineReworks);

            if (becameWorse)
            {
                regressed++;
            }
            else if (becameBetter)
            {
                improved++;
            }
            else
            {
                unchanged++;
            }
        }

        var passRateBefore = Math.Round((double)passedBefore / cases.Count, 4);
        var passRateAfter = Math.Round((double)passedAfter / cases.Count, 4);
        var verdict = regressed > 0
            ? "worse"
            : (improved > 0 || (passedAfter >= passedBefore && netTokenDelta < 0))
                ? "better"
                : "same";

        return new ReplaySummary(cases.Count, improved, regressed, unchanged, passRateBefore, passRateAfter, netTokenDelta, verdict);
    }
}
