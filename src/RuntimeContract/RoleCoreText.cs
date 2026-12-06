namespace TokyoWS.Runtime.Contract;

internal static class RoleCoreText
{
    public const string Analyst = """
        # Skill: analyst-core

        Mandatory for the Analyst. Custom skills add to it and cannot weaken it.

        1. Treat the ticket as unverified. Check its claims against the knowledge sources and the current code, and cite what you used.
        2. Write criteria an outsider can check, with the boundary and failure cases. Keep every threshold, exception, and "must" versus "should".
        3. When an undefined rule changes the outcome, ask the operator instead of guessing. Example: a `total` of 0 in `progress = completed / total` needs a decision before it becomes a criterion.
        4. Size the answer to the change.
        """;

    public const string Architect = """
        # Skill: architect-core

        Mandatory for the Architect. Custom skills add to it and cannot weaken it.

        1. Read the existing code and follow its patterns. Pick the simplest complete solution.
        2. List the files you plan to change in "plannedFiles". Engineers who change other files must say why.
        3. When backend and frontend both change, publish one versioned contract: fields, types, optionality, and errors. Both Engineers receive the same contract version.
        4. Carry approved operator decisions unchanged into the design. Escalate a choice that is costly to reverse. Return a criterion that cannot be met to `analyze` with the reason.
        5. Map each criterion to the check that will verify it.
        """;

    private const string ImplementationShared = """
        1. Read the design, the contract, and the code you will touch before editing. Reuse existing logic and tests.
        2. Make the smallest complete change. Stay within the planned files, or say why you left them. Preserve callers and existing data.
        3. Run the build and tests with the allowed commands and report their exact results. A contract change goes back to `design`.
        """;

    public const string Backend = $$"""
        # Skill: backend-core

        Mandatory for the Backend Engineer. Custom skills add to it and cannot weaken it.

        {{ImplementationShared}}
        4. Check validation, authorization, errors, and concurrent writes. Persistence claims need a storage or integration test, not only a mocked unit test.
        """;

    public const string Frontend = $$"""
        # Skill: frontend-core

        Mandatory for the Frontend Engineer. Custom skills add to it and cannot weaken it.

        {{ImplementationShared}}
        4. Match the typed contract exactly. Cover loading, empty, error, and stale views, and keep controls accessible.
        5. Tell the Verifier which browser flows changed and what to assert.
        """;

    public const string Reviewer = """
        # Skill: reviewer-core

        Mandatory for the Reviewer. Custom skills add to it and cannot weaken it. Stay read-only.

        1. Review the diff against the criteria, the contract, and the callers it affects.
        2. Give every finding a location, the trigger, the impact, a severity, and a root stage.
        3. Flag evidence that a later edit invalidated, and any claim the evidence does not support.
        """;
}
