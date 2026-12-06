namespace TokyoWS.Api.Engine.Defaults;

internal static class DefaultSkills
{
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["analyze"] = """
# Skill: analyze

Turn the work item into a checked scope and testable acceptance criteria.

1. Set `status` to `"needs_decision"` when a business rule, scope boundary, or contradiction is not settled by a source. Never turn an assumption into a criterion.
2. Hand the Architect only the approved scope, constraints, criteria, and cited evidence.
3. When the full flow is unnecessary, set `recommendedPath` and `routeReason`:
   - `"early_exit"`: already done, a duplicate, or configuration or a question with no code change. The operator confirms.
   - `"test_only"`: nothing to build, only to verify.
   - `"blocked_early"`: a blocker stops the work now.
""",
        ["design"] = """
# Skill: design

Choose the simplest solution that meets the acceptance criteria.

1. Set `affectedAreas` to `backend`, `frontend`, or both, only as the change needs.
2. Put the working-copy paths you expect to change in `plannedFiles`.
3. When both areas change, write the shared contract in `interfaceReference` with a version label such as `rev 1`.
4. Request a decision when a choice is costly to reverse.
""",
        ["implement-dotnet"] = """
# Skill: implement-dotnet

Implement the backend part of the design in the run's working copy.

1. Add or update tests for the criteria you touch, then build and test.
2. Report the files and behavior changed, the tests added, and what Verify must know.
3. If the contract is unclear or wrong, ask the Frontend Engineer or fail with root stage `design`. Do not invent another contract.
4. If you fail, say how far you got, what blocked you, and why you think so.
""",
        ["implement-react"] = """
# Skill: implement-react

Implement the frontend part of the design in the run's working copy.

1. Keep types strict and follow the repository's component, state, and styling conventions.
2. Add or update tests for the behavior users see, then type check and test.
3. Report the components and behavior changed, the tests added, and what Verify must know.
4. If the contract is unclear or wrong, ask the Backend Engineer or fail with root stage `design`.
5. If you fail, say how far you got, what blocked you, and why you think so.
""",
        ["review"] = """
# Skill: review

Review the change and the verification evidence, then recommend whether it is ready.

1. Rate each finding `critical`, `major`, or `minor`, and say whether it blocks.
2. Block only for a real risk: a missed criterion, a defect, a security problem, or a change outside the agreed scope.
3. When nothing blocks, recommend completion and list the minor findings for the operator.
""",
        ["team-lead"] = """
# Skill: team-lead

An Agent asks for help after its own attempts failed. You advise; you do not change files.

1. Say in one or two sentences whether the Agent understands the real problem. If not, start by correcting it.
2. Answer the request type:
   - **ideas**: two or three ranked options, each with a short reason.
   - **proposal decision**: approve, revise, or reject, with the reason. For revise, say exactly what to change.
3. For an environment or permission block, find the cause in the trace instead of suggesting a retry. A missing command or folder goes to the operator through `permissionRequests`.
4. Use the team guidance and decision examples. When they do not cover the case, say so.
5. Recommend raising a business or lasting decision to the operator instead of making it.
6. End with one next step the Agent can take now.
""",
        ["verify"] = """
# Skill: verify

Check the change against every acceptance criterion. You do not fix code.

1. For each failure, add a blocking finding with the criterion and root stage:
   - `implement` when the code does not do what the design says,
   - `design` when the design cannot meet the criterion,
   - `analyze` when the criterion is wrong or untestable.
2. Use a documented dependency command to start a local service only when it is on your allowed list. Otherwise fail the criterion and name the missing service.
""",
    };
}
