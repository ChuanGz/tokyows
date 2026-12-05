using System.Text.Json;

namespace TokyoWS.Api.Engine;

internal sealed record DemoScenario(string Id, string Title, IReadOnlyList<DemoRun> Runs, IReadOnlyList<DemoProposal> Proposals)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static DemoScenario Load(string resourceName)
    {
        using var stream = typeof(DemoScenario).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"The demo scenario '{resourceName}' is not bundled.");
        return JsonSerializer.Deserialize<DemoScenario>(stream, Json)
            ?? throw new InvalidOperationException($"The demo scenario '{resourceName}' is empty.");
    }
}

internal sealed record DemoRun(string WorkKey, IReadOnlyList<string> Shows, DemoOperator Operator, IReadOnlyList<DemoReply> Replies, IReadOnlyList<DemoReply>? LiveReplies)
{
    public bool StaysOpen => Operator.StopAtGate is not null;
}

internal sealed record DemoOperator(
    IReadOnlyList<DemoGate>? Gates,
    IReadOnlyList<DemoDecision>? Decisions,
    IReadOnlyList<DemoAdvice>? AdviceFeedback,
    IReadOnlyList<DemoAlert>? Alerts,
    string? StopAtGate);

internal sealed record DemoGate(string Gate, bool Approve, string Note);

internal sealed record DemoDecision(string Choice, string? Note);

internal sealed record DemoAdvice(string Verdict, string? Note);

internal sealed record DemoAlert(string Note);

internal sealed record DemoReply(string Key, JsonElement Reply);

internal sealed record DemoProposal(
    string Signal,
    string TargetKind,
    string TargetId,
    string Title,
    string Evidence,
    string Append,
    JsonElement Evaluation,
    string Advance,
    string? Note);
