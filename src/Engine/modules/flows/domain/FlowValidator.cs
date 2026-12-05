using System.Text.RegularExpressions;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Flows.Domain;

internal static partial class FlowValidator
{
    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex Key();

    public static IReadOnlyList<FlowProblem> Validate(FlowDefinition flow, IReadOnlySet<string>? staffedRoles)
    {
        var problems = new List<FlowProblem>();
        if (!Key().IsMatch(flow.Key))
        {
            problems.Add(new FlowProblem("flow", "The flow key must be lowercase letters, digits, and dashes."));
        }

        if (flow.Stages.Count == 0)
        {
            problems.Add(new FlowProblem(flow.Key, "The flow has no stages, so Done is unreachable."));
            return problems;
        }

        var keys = flow.Stages.Select(stage => stage.Key).ToList();
        foreach (var duplicate in keys.GroupBy(key => key).Where(group => group.Count() > 1))
        {
            problems.Add(new FlowProblem(duplicate.Key, "Stage keys must be unique."));
        }

        var gated = false;
        for (var index = 0; index < flow.Stages.Count; index++)
        {
            var stage = flow.Stages[index];
            var subject = string.IsNullOrWhiteSpace(stage.Key) ? $"stage {index + 1}" : stage.Key;
            if (stage.Number != index + 1)
            {
                problems.Add(new FlowProblem(subject, $"Stage numbers must run 1, 2, 3… in order; found {stage.Number} at position {index + 1}."));
            }

            if (!Key().IsMatch(stage.Key))
            {
                problems.Add(new FlowProblem(subject, "The stage key must be lowercase letters, digits, and dashes."));
            }

            if (!Enum.IsDefined(stage.OutputKind))
            {
                problems.Add(new FlowProblem(subject, $"Output kind '{stage.OutputKind}' is unknown."));
            }

            if (stage.OwnerRole is not null && stage.HasAssignments)
            {
                problems.Add(new FlowProblem(subject, "A stage has either one owner role or assignments, not both."));
            }

            if (stage.OwnerRole is null && !stage.HasAssignments)
            {
                problems.Add(new FlowProblem(subject, "The stage has no owner: set an owner role or assignments."));
            }

            if (staffedRoles is not null)
            {
                foreach (var role in new[] { stage.OwnerRole }.Concat(stage.Assignments.Values).OfType<string>().Distinct().Where(role => !staffedRoles.Contains(role)))
                {
                    problems.Add(new FlowProblem(subject, $"No Agent in the team has the role '{role}'."));
                }
            }

            if (stage.OutputKind == OutputKind.Implementation && !gated)
            {
                problems.Add(new FlowProblem(subject, "Code is written before any the operator gate. Add a gate (for example design-approval) to an earlier stage."));
            }

            if (stage.GateAfter is not null)
            {
                if (!Key().IsMatch(stage.GateAfter))
                {
                    problems.Add(new FlowProblem(subject, "The gate key must be lowercase letters, digits, and dashes."));
                }

                gated = true;
            }

            foreach (var target in stage.ReworkTargets)
            {
                if (!keys.Contains(target))
                {
                    problems.Add(new FlowProblem(subject, $"Rework target '{target}' is not a stage."));
                }
                else if (!flow.IsBefore(target, stage.Key))
                {
                    problems.Add(new FlowProblem(subject, $"Rework target '{target}' is not an earlier stage, so it would skip work or loop forward."));
                }
            }
        }

        var hasRework = flow.Stages.Any(stage => stage.ReworkTargets.Count > 0);
        if (hasRework && flow.Limits.MaxReworksPerRun < 1)
        {
            problems.Add(new FlowProblem("limits", "The flow has rework loops but no rework limit. Set the maximum reworks per run to 1 or more."));
        }

        if (flow.Limits.FailuresBeforeGuidance < 1 || flow.Limits.AttemptsAfterGuidance < 0 || flow.Limits.UpstreamAlertThreshold < 1)
        {
            problems.Add(new FlowProblem("limits", "Failures before guidance and the upstream alert threshold must be 1 or more; attempts after guidance 0 or more."));
        }

        if (flow.Limits.MaxTokensPerStage is <= 0 || flow.Limits.MaxTokensPerRun is <= 0)
        {
            problems.Add(new FlowProblem("limits", "Token budget limits must be 1 or more when set."));
        }

        if (flow.Limits.MaxCostUsdPerRun is <= 0m)
        {
            problems.Add(new FlowProblem("limits", "Cost budget limit must be greater than 0 when set."));
        }

        if (flow.Limits.StuckFailureThreshold is < 2)
        {
            problems.Add(new FlowProblem("limits", "Stuck failure threshold must be 2 or more when set."));
        }

        return problems;
    }
}
