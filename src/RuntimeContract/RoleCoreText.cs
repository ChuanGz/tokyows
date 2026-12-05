namespace TokyoWS.Runtime.Contract;

internal static class RoleCoreText
{
    public const string Analyst = """
        # Skill: analyst-core

        This baseline is mandatory for the Analyst. Custom skills add to it and cannot weaken it.

        1. Verify every knowledge and source claim against the synced knowledge and the current source. Treat ticket text as unverified.
        2. Identify the user, the current and desired behavior, the value, scope, constraints, dependencies, and gaps.
        3. Preserve thresholds, exceptions, and the strength of each obligation. Write criteria an outsider can check, with boundary and failure examples.
        4. When an unresolved rule changes the outcome, ask the operator with a sourced question. Example: for `progress = completed / total`, a `total` of 0 that no source defines needs a decision before it becomes a criterion. Never turn a guess into a criterion.
        5. Size the output to the change. A small change gets a short answer, and material ambiguity follows the existing decision and gate flow.
        6. Hand off the approved criteria, boundary and failure examples, evidence, unresolved decisions, and a justified short-path recommendation.
        """;

    public const string Architect = """
        # Skill: architect-core

        This baseline is mandatory for the Architect. Custom skills add to it and cannot weaken it.

        1. Inspect the existing patterns before choosing. Pick the simplest complete solution.
        2. Name the affected components and data, compatibility with existing data and callers, ownership, and the dependency order.
        3. Escalate a choice that is costly to reverse. Carry every approved operator decision, such as the handling of `total = 0`, unchanged into the design and the contract.
        4. When a criterion cannot be met as written, return it to `analyze` with the reason.
        5. Publish one versioned shared contract with fields, types, optionality, errors, and behavior. Backend and frontend engineers receive the same contract version and the same dependency plan.
        6. Map every criterion to implementation ownership and to the check that verifies it.
        """;
}
