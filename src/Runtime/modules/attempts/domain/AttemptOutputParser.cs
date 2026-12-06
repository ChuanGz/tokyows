using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;

namespace TokyoWS.Runtime.Modules.Attempts.Domain;

internal static class AttemptOutputParser
{
    public static (AttemptResult? Result, string? Error) Parse(string json, string producerLabel)
    {
        AttemptOutput? output;
        try
        {
            output = JsonSerializer.Deserialize<AttemptOutput>(json, RuntimeJson.Options);
        }
        catch (JsonException exception)
        {
            return (null, $"The response is not valid JSON for the attempt schema: {exception.Message}");
        }

        if (output is null)
        {
            return (null, "The response was empty.");
        }

        var status = output.Status switch
        {
            "completed" => AttemptStatus.Completed,
            "failed" => AttemptStatus.Failed,
            "needs_decision" => AttemptStatus.NeedsDecision,
            _ => (AttemptStatus?)null,
        };
        if (status is null)
        {
            return (null, $"Unknown status '{output.Status}'.");
        }

        if (status == AttemptStatus.NeedsDecision && output.Decision is null)
        {
            return (null, "Status is needs_decision but no decision was described.");
        }

        var result = new AttemptResult(
            status.Value,
            output.Summary ?? string.Empty,
            output.Output ?? string.Empty,
            output.Handoff is null ? null : new Handoff(output.Handoff.Goal ?? string.Empty, output.Handoff.Context ?? string.Empty, output.Handoff.ExpectedOutput ?? string.Empty, output.Handoff.OpenQuestions ?? []),
            Clean(output.Criteria),
            Clean(output.AffectedAreas).Select(area => area.ToLowerInvariant()).Distinct().ToList(),
            Blank(output.InterfaceReference),
            (output.CriterionResults ?? []).Select(item => new CriterionResult(item.Criterion ?? string.Empty, item.Passed, item.Evidence ?? string.Empty)).ToList(),
            (output.Findings ?? []).Select(item => new Finding(item.Text ?? string.Empty, item.Severity ?? "minor", item.Blocking, Blank(item.RootStage)?.ToLowerInvariant(), Blank(item.Criterion))).ToList(),
            output.ReadyForCompletion,
            output.Decision is null
                ? null
                : new DecisionRequest(
                    output.Decision.Kind == "lasting_impact" ? DecisionKind.LastingImpact : DecisionKind.Business,
                    output.Decision.Question ?? string.Empty,
                    output.Decision.Recommendation ?? string.Empty,
                    output.Decision.Reason ?? string.Empty,
                    output.Decision.Consequence ?? string.Empty,
                    Clean(output.Decision.Options)),
            (output.Trace ?? []).Select(step => new TraceStep(step.Step ?? string.Empty, step.Approach ?? string.Empty, Blank(step.Blocker), Blank(step.Diagnosis), Blank(step.Evidence))).ToList(),
            output.Diagnosis is null ? null : new Diagnosis(output.Diagnosis.Known, Blank(output.Diagnosis.Cause), Blank(output.Diagnosis.RootStage)?.ToLowerInvariant(), Blank(output.Diagnosis.Confident), Blank(output.Diagnosis.Unsure)),
            output.RequestType switch
            {
                "ideas" => RequestType.Ideas,
                "proposal_decision" => RequestType.ProposalDecision,
                _ => null,
            },
            Blank(output.UnresolvedQuestion),
            Blank(output.Proposal),
            (output.Questions ?? []).Where(question => !string.IsNullOrWhiteSpace(question.Question)).Select(question => new AgentQuestion((question.ToRole ?? string.Empty).ToLowerInvariant(), question.Question!)).ToList(),
            (output.Evidence ?? []).Select(item => new EvidenceItem(item.Kind ?? "note", item.Title ?? "Evidence", item.Content ?? string.Empty, producerLabel)).ToList(),
            [],
            output.RecommendedPath?.ToLowerInvariant() switch
            {
                "early_exit" => RoutePath.EarlyExit,
                "test_only" => RoutePath.TestOnly,
                "blocked_early" => RoutePath.BlockedEarly,
                "standard" => RoutePath.Standard,
                _ => null,
            },
            Blank(output.RouteReason))
        {
            PlannedFiles = Clean(output.PlannedFiles).Select(path => path.Replace('\\', '/')).Distinct(StringComparer.Ordinal).ToList(),
            PermissionNeeds = (output.PermissionRequests ?? [])
                .Where(item => item.Kind is PermissionKinds.Command or PermissionKinds.Directory && !string.IsNullOrWhiteSpace(item.Value))
                .Select(item => new PermissionNeed(item.Kind!, item.Value!.Trim(), Blank(item.Reason) ?? "No reason given."))
                .Distinct()
                .ToList(),
        };

        return (result, null);
    }

    private static List<string> Clean(List<string>? values) =>
        (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToList();

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record AttemptOutput(
        string? Status,
        string? Summary,
        string? Output,
        HandoffOutput? Handoff,
        List<string>? Criteria,
        List<string>? AffectedAreas,
        string? InterfaceReference,
        List<CriterionOutput>? CriterionResults,
        List<FindingOutput>? Findings,
        bool? ReadyForCompletion,
        DecisionOutput? Decision,
        List<TraceOutput>? Trace,
        DiagnosisOutput? Diagnosis,
        string? RequestType,
        string? UnresolvedQuestion,
        string? Proposal,
        List<QuestionOutput>? Questions,
        List<EvidenceOutput>? Evidence,
        string? RecommendedPath = null,
        string? RouteReason = null,
        List<PermissionRequestOutput>? PermissionRequests = null,
        List<string>? PlannedFiles = null);

    private sealed record PermissionRequestOutput(string? Kind, string? Value, string? Reason);

    private sealed record HandoffOutput(string? Goal, string? Context, string? ExpectedOutput, List<string>? OpenQuestions);

    private sealed record CriterionOutput(string? Criterion, bool Passed, string? Evidence);

    private sealed record FindingOutput(string? Text, string? Severity, bool Blocking, string? RootStage, string? Criterion);

    private sealed record DecisionOutput(string? Kind, string? Question, string? Recommendation, string? Reason, string? Consequence, List<string>? Options);

    private sealed record TraceOutput(string? Step, string? Approach, string? Blocker, string? Diagnosis, string? Evidence);

    private sealed record DiagnosisOutput(bool Known, string? Cause, string? RootStage, string? Confident, string? Unsure);

    private sealed record QuestionOutput(string? ToRole, string? Question);

    private sealed record EvidenceOutput(string? Kind, string? Title, string? Content);
}
