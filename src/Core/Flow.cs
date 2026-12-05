namespace TokyoWS.Core;

public sealed record StepResult(bool Passed, string Detail);

public sealed record StepReport(string Key, string Label, StepResult Result);

public sealed record RunReport(bool Passed, IReadOnlyList<StepReport> Steps);

public sealed record FlowStep(string Key, string Label, Func<StepResult> Check);

public sealed class Flow
{
    private readonly FlowStep[] steps;

    public Flow(IEnumerable<FlowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        this.steps = steps.ToArray();

        if (this.steps.Length == 0)
        {
            throw new ArgumentException("Add at least one step.", nameof(steps));
        }

        if (this.steps.Any(step => string.IsNullOrWhiteSpace(step.Key) || string.IsNullOrWhiteSpace(step.Label)))
        {
            throw new ArgumentException("Every step needs a key and label.", nameof(steps));
        }

        if (this.steps.DistinctBy(step => step.Key, StringComparer.Ordinal).Count() != this.steps.Length)
        {
            throw new ArgumentException("Step keys must be unique.", nameof(steps));
        }
    }

    public RunReport Run()
    {
        var reports = new List<StepReport>(steps.Length);
        foreach (var step in steps)
        {
            var result = step.Check();
            reports.Add(new StepReport(step.Key, step.Label, result));

            if (!result.Passed)
            {
                return new RunReport(false, reports.AsReadOnly());
            }
        }

        return new RunReport(true, reports.AsReadOnly());
    }
}
