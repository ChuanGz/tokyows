using System.Text.Json;
using TokyoWS.Core;

namespace TokyoWS.Api;

internal sealed record Verification(bool Passed, string Evidence);

internal sealed record Sample(
    string Id,
    string Project,
    string Title,
    string Request,
    string Analysis,
    string Plan,
    string Implementation,
    Verification Verification,
    string Feedback)
{
    public Flow BuildFlow(bool feedback = true)
    {
        FlowStep[] steps = [
        new FlowStep("analysis", "Analysis", StepKind.Analysis, () => new StepResult(true, Analysis)),
        new FlowStep("plan", "Plan", StepKind.Plan, () => new StepResult(true, Plan), ApprovalAfter: true),
        new FlowStep("implementation", "Implementation", StepKind.Implementation, () => new StepResult(true, Implementation)),
        new FlowStep("verification", "Verification", StepKind.Verification, () => new StepResult(Verification.Passed, Verification.Evidence)),
        new FlowStep("feedback", "Feedback", StepKind.Feedback, () => new StepResult(true, Feedback)),
        ];
        return new Flow(feedback ? steps : steps[..^1]);
    }
}

internal sealed class WorkflowSamples
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Sample> samples;

    private WorkflowSamples(IEnumerable<Sample> samples)
    {
        this.samples = samples.ToDictionary(sample => sample.Id, StringComparer.Ordinal);
    }

    public IEnumerable<Sample> All => samples.Values;

    public Sample? Find(string id) => samples.GetValueOrDefault(id);

    public static WorkflowSamples Load()
    {
        var assembly = typeof(WorkflowSamples).Assembly;
        var samples = new List<Sample>();
        foreach (var resource in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
        {
            if (!resource.StartsWith("WorkflowSamples.", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("A bundled workflow sample is missing.");
            var records = JsonSerializer.Deserialize<Sample[]>(stream, Json)
                ?? throw new InvalidOperationException("A bundled workflow sample is invalid.");
            samples.AddRange(records);
        }

        return new WorkflowSamples(samples);
    }
}
