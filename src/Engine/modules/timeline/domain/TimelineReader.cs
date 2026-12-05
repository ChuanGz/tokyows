using System.Text.Json;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Timeline.Contract;

namespace TokyoWS.Engine.Modules.Timeline.Domain;

internal sealed class TimelineReader(EngineOptions options) : ITimeline
{
    public async Task<IReadOnlyList<TimelineEntry>> ForRunAsync(DbSession session, string runId, long afterSeq = 0)
    {
        var rows = await session.QueryAsync(
            "SELECT seq, type, payload, occurred_at FROM event_log WHERE run_id = @RunId AND seq > @After ORDER BY seq",
            reader => (Seq: reader.Number("seq"), Type: reader.Required("type"), Payload: reader.Required("payload"), At: reader.Time("occurred_at")),
            new { RunId = runId, After = afterSeq });

        return rows.Select(row =>
        {
            using var document = JsonDocument.Parse(row.Payload);
            var payload = document.RootElement.Clone();
            var (category, actor, summary) = Describe(row.Type, payload);
            return new TimelineEntry(row.Seq, row.At, row.Type, category, actor, summary, payload);
        }).ToList();
    }

    private (TimelineCategory Category, string Actor, string Summary) Describe(string type, JsonElement e) => type switch
    {
        "runs.started" => (TimelineCategory.Run, S(e, "startedBy"), $"Started a run for {S(e, "workKey")}: {S(e, "workTitle")}."),
        "runs.state-changed" => (TimelineCategory.Run, S(e, "actorLabel"), $"Run is {Humanize(S(e, "to"))}. {S(e, "reason")}"),
        "runs.resume-requested" => (TimelineCategory.Human, S(e, "actorLabel"), $"Resumed the run: {S(e, "reason")}"),
        "stages.entered" => (TimelineCategory.Stage, Labels.WorkflowEngine, $"{S(e, "stageNumber")} · {S(e, "stageName")} started{Round(e)}. {S(e, "reason")}"),
        "stages.attempt-queued" => (TimelineCategory.Stage, Labels.WorkflowEngine, $"Assigned {S(e, "agentLabel")} to {S(e, "stageName")}{Area(e)}{Because(S(e, "trigger"))}."),
        "stages.attempt-started" => (TimelineCategory.Work, S(e, "agentLabel"), $"Started working on {S(e, "stageName")}{Area(e)}."),
        "stages.attempt-finished" => (TimelineCategory.Work, S(e, "agentLabel"), $"{Outcome(S(e, "status"))} {S(e, "stageName")}{Area(e)}: {S(e, "summary")}"),
        "stages.rework-requested" => (TimelineCategory.Stage, S(e, "raisedBy"), $"Sent work back to {S(e, "targetStage")} (cause #{S(e, "causeCount")} from that stage): {S(e, "reason")}"),
        "handoffs.sent" => (TimelineCategory.Handoff, S(e, "senderLabel"), $"Handed off to {S(e, "recipientLabel")}: {S(e, "goal")}"),
        "handoffs.question-asked" => (TimelineCategory.Handoff, S(e, "fromLabel"), $"Asked the {S(e, "toRole")}: {S(e, "question")}"),
        "handoffs.question-answered" => (TimelineCategory.Handoff, S(e, "toLabel"), $"Answered {S(e, "fromLabel")}: {S(e, "answer")}"),
        "handoffs.conflict-unresolved" => (TimelineCategory.Alert, S(e, "toLabel"), $"Could not settle {S(e, "fromLabel")}'s question: {S(e, "blocker")}"),
        "gates.opened" => (TimelineCategory.Human, Labels.WorkflowEngine, $"Waiting for {options.OperatorLabel} to approve {Humanize(S(e, "gateKey"))}: {S(e, "summary")}"),
        "gates.decided" => (TimelineCategory.Human, S(e, "actorLabel"), B(e, "approved") ? $"Approved {Humanize(S(e, "gateKey"))}." : $"Rejected {Humanize(S(e, "gateKey"))}: {S(e, "reason")}"),
        "decisions.requested" => (TimelineCategory.Human, S(e, "requestedBy"), $"Needs a decision from {options.OperatorLabel}: {S(e, "question")} Recommends: {Prose.Sentence(S(e, "recommendation"))}"),
        "decisions.made" => (TimelineCategory.Human, S(e, "actorLabel"), $"Decided: {Prose.Sentence(S(e, "choice"))}"),
        "escalations.requested" => (TimelineCategory.Escalation, S(e, "requesterLabel"), $"Asked the Team Lead for {(S(e, "requestType") == "ProposalDecision" ? "a decision on a proposal" : "ideas")}: {S(e, "question")}"),
        "escalations.answered" => (TimelineCategory.Escalation, S(e, "advisorLabel"), B(e, "available") ? $"Advised: {S(e, "recommendedNextStep")}" : $"Could not advise: {S(e, "rationale")}"),
        "escalations.feedback-recorded" => (TimelineCategory.Human, S(e, "actorLabel"), $"Marked the Team Lead's advice as {S(e, "verdict")}."),
        "lessons.recorded" => (TimelineCategory.Human, S(e, "recordedBy"), $"Recorded a team lesson for later runs: {S(e, "lesson")}"),
        "alerts.raised" => (TimelineCategory.Alert, Labels.WorkflowEngine, $"Alert for {options.OperatorLabel}: {Prose.Sentence(S(e, "title"))} {S(e, "actionNeeded")}"),
        "alerts.repeated" => (TimelineCategory.Alert, Labels.WorkflowEngine, $"The same alert happened again ({S(e, "occurrences")} times)."),
        "alerts.resolved" => (TimelineCategory.Human, S(e, "actorLabel"), "Resolved an alert."),
        "notifications.sent" => (TimelineCategory.Alert, Labels.WorkflowEngine, $"Notified {S(e, "channel")}."),
        "notifications.failed" => (TimelineCategory.Alert, Labels.WorkflowEngine, $"Could not notify {S(e, "channel")}: {S(e, "error")}"),
        _ => (TimelineCategory.Run, Labels.WorkflowEngine, type),
    };

    private static string S(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : string.Empty;

    private static bool B(JsonElement e, string name) => e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string Area(JsonElement e) => S(e, "area") is { Length: > 0 } area ? $" ({area})" : string.Empty;

    private static string Round(JsonElement e) => S(e, "round") is { Length: > 0 } round && round != "1" ? $" (round {round})" : string.Empty;

    private static string Because(string trigger) => trigger switch
    {
        "retry" => " to try again",
        "guidance" => " with the Team Lead's guidance",
        "decision" => " with the operator's decision",
        "resume" => " after the operator resumed the run",
        "rework" => " to rework an upstream cause",
        "revision" => " with the operator's requested changes",
        _ => string.Empty,
    };

    private static string Outcome(string status) => status switch
    {
        "Completed" => "Completed",
        "Failed" => "Did not reach the goal of",
        "NeedsDecision" => "Needs a decision to continue",
        _ => "Could not run",
    };

    private static string Humanize(string value)
    {
        var text = new System.Text.StringBuilder();
        foreach (var character in value)
        {
            if (character == '-')
            {
                text.Append(' ');
            }
            else if (char.IsUpper(character) && text.Length > 0)
            {
                text.Append(' ').Append(char.ToLowerInvariant(character));
            }
            else
            {
                text.Append(char.ToLowerInvariant(character));
            }
        }

        return text.ToString();
    }
}
