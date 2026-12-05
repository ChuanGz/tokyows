using System.Text.RegularExpressions;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Selection.Domain;

internal static partial class OutcomeClassifier
{
    public const string NoModelPrefix = "No model available";

    [GeneratedRegex(@"(usage|rate|5-hour|weekly|session)\s+limit|hit your (\w+\s+)?limit|quota (exceeded|exhausted)|\b429\b|too many requests", RegexOptions.IgnoreCase)]
    private static partial Regex Quota();

    [GeneratedRegex(@"not installed|not on PATH|was not found on PATH|is not supported", RegexOptions.IgnoreCase)]
    private static partial Regex Unavailable();

    [GeneratedRegex(@"permission denied|access denied|not permitted|(policy|sandbox)\s+(blocked|rejected|denied)|\b(was|were|are|is)\s+(both\s+)?denied\b|denied in don.t-ask|could not be read", RegexOptions.IgnoreCase)]
    private static partial Regex Permission();

    public static ExecutionOutcome Classify(AttemptResult result)
    {
        var text = Text(result);
        return result.Status switch
        {
            AttemptStatus.Completed => ExecutionOutcome.Success,
            AttemptStatus.NeedsDecision => ExecutionOutcome.NeedsDecision,
            AttemptStatus.Failed => Permission().IsMatch(text) ? ExecutionOutcome.PermissionDenied : ExecutionOutcome.TechnicalFailure,
            _ when result.Summary.StartsWith(NoModelPrefix, StringComparison.Ordinal) => ExecutionOutcome.NoModelAvailable,
            _ when Quota().IsMatch(text) => ExecutionOutcome.QuotaExceeded,
            _ when Unavailable().IsMatch(text) => ExecutionOutcome.ProviderUnavailable,
            _ when Permission().IsMatch(text) => ExecutionOutcome.PermissionDenied,
            _ => ExecutionOutcome.TransientError,
        };
    }

    public static bool IsOwnStage(AttemptResult result, string stageKey) =>
    result.Diagnosis?.RootStageKey is not { Length: > 0 } root || string.Equals(root, stageKey, StringComparison.OrdinalIgnoreCase);

    private static string Text(AttemptResult result) =>
        string.Join(
            "\n",
            new[] { result.Summary, result.Diagnosis?.Cause, result.UnresolvedQuestion }
                .Concat(result.Trace.Select(step => step.Blocker))
                .OfType<string>());
}
