namespace TokyoWS.Core;

public enum RunState
{
    AwaitingApproval,
    Passed,
    Stopped,
    Rejected,
}

public enum StepKind
{
    Analysis,
    Plan,
    Implementation,
    Verification,
    Feedback,
}

public sealed record FlowStage(string Key, string Label, StepKind Kind, bool ApprovalAfter);

public sealed record StepResult(bool Passed, string Detail);

public sealed record StepReport(string Key, string Label, StepResult Result);

public sealed record RunReport(RunState State, IReadOnlyList<StepReport> Steps, string? Gate = null)
{
    public bool Passed => State == RunState.Passed;
}

public sealed record FlowStep(
    string Key,
    string Label,
    StepKind Kind,
    Func<StepResult> Check,
    bool ApprovalAfter = false);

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

        RequireImplementationGate(this.steps);
    }

    public IReadOnlyList<FlowStage> Describe() =>
        steps.Select(step => new FlowStage(step.Key, step.Label, step.Kind, step.ApprovalAfter)).ToArray();

    public FlowRun Start() => new(steps);

    public RunReport Run() => Start().Report;

    public FlowRun Resume(RunReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.State != RunState.AwaitingApproval || report.Steps.Count == 0 || report.Steps.Count > steps.Length)
        {
            throw new ArgumentException("Expected a paused run.", nameof(report));
        }

        var last = steps[report.Steps.Count - 1];
        var prefix = steps.Take(report.Steps.Count).Select(step => step.Key);
        if (!last.ApprovalAfter || last.Key != report.Gate ||
            !prefix.SequenceEqual(report.Steps.Select(step => step.Key), StringComparer.Ordinal) ||
            report.Steps.Any(step => !step.Result.Passed))
        {
            throw new ArgumentException("The run does not match this flow.", nameof(report));
        }

        return new FlowRun(steps, report);
    }

    private static void RequireImplementationGate(IEnumerable<FlowStep> steps)
    {
        var gated = false;
        foreach (var step in steps)
        {
            if (step.Kind == StepKind.Implementation && !gated)
            {
                throw new ArgumentException("Add an approval gate before implementation.", nameof(steps));
            }

            gated |= step.ApprovalAfter;
        }
    }
}

public sealed class FlowRun
{
    private readonly FlowStep[] steps;

    internal FlowRun(FlowStep[] steps, RunReport? report = null)
    {
        this.steps = steps;
        Report = report ?? Continue([]);
    }

    public RunReport Report { get; private set; }

    public RunReport Decide(bool approved)
    {
        if (Report.State != RunState.AwaitingApproval)
        {
            throw new InvalidOperationException("The run is not waiting for approval.");
        }

        Report = approved ? Continue(Report.Steps) : Report with { State = RunState.Rejected, Gate = null };
        return Report;
    }

    private RunReport Continue(IReadOnlyList<StepReport> earlierSteps)
    {
        var reports = new List<StepReport>(earlierSteps);
        foreach (var step in steps.Skip(reports.Count))
        {
            var result = step.Check();
            reports.Add(new StepReport(step.Key, step.Label, result));

            if (!result.Passed)
            {
                return new RunReport(RunState.Stopped, reports.AsReadOnly());
            }

            if (step.ApprovalAfter)
            {
                return new RunReport(RunState.AwaitingApproval, reports.AsReadOnly(), step.Key);
            }
        }

        return new RunReport(RunState.Passed, reports.AsReadOnly());
    }
}
