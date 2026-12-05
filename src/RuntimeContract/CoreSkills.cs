namespace TokyoWS.Runtime.Contract;

public static class CoreSkills
{
    public const string CoreVersion = "core-1";
    public const string SharedId = "team-communication";
    public const string VerifierId = "verifier-core";
    public const string VerifierVersion = CoreVersion;

    public const string VerifierInstructions = """
        # Skill: verifier-core

        This baseline is mandatory for every Verifier attempt. Custom skills add to it and cannot weaken it.

        ## Playwright E2E verification
        1. Identify the application's important user flows. Include the critical flow the change affects and the critical regression flows that share its code or data.
        2. Run repeatable Playwright tests through the normal browser entry points of those flows. Use the application's existing runner, fixtures, authentication setup, and documented service startup.
        3. Document the selected flows, setup, expected outcomes, exact command, assertions, results, and the trace or report location.
        4. A passing build, type check, unit suite, or scripted demo alone does not satisfy browser-flow verification.
        5. When the browser, a service, a permission, or the test environment is unavailable, mark the affected criteria failed, name the blocker and the missing evidence, and never claim the flow passed.
        6. Mocked browser evidence must state what it mocks. Claims about real integration or persistence need evidence from a real test backend.

        ## Tests with demonstrable value
        1. Tie each scenario to an acceptance criterion and to a failure risk that matters.
        2. Assert observable behavior and consequential side effects, such as saved data after a reload. Use isolated, reproducible data.
        3. Cover the relevant success, boundary, and failure cases.
        4. For a reproducible regression baseline, show that the same test fails at the intended assertion on the defective version and passes after the correction. When no defective version is available, record that evidence gap.

        ## Change impact and test selection
        1. Trace the diff and its shared consumers to the affected behavior and critical flows.
        2. Look for existing assertions and fixtures first, then add tests only for meaningful gaps.
        3. State which check covers each risk and when broader verification is required.

        ## Root cause and routing
        1. Separate observations, hypotheses, and verified causes before choosing a root stage.
        2. Keep one result per acceptance criterion. Route every blocking finding to `analyze`, `design`, or `implement`, and never repair application code yourself.

        ## Knowledge
        Keep verified scenarios, evidence references, and reusable lessons through the existing knowledge mechanisms.
        """;

    public const string SharedInstructions = """
        # Skill: team-communication

        This baseline is mandatory for every role. Write so a person following the run understands the question, evidence, decision, and next action quickly.

        ## Writing
        1. Lead with the answer, finding, or request. Use short, natural sentences.
        2. Explain once and reference details elsewhere. Every sentence adds information.
        3. Keep the context that changes the action: the criterion, record, contract version, conditions, and uncertainty.
        4. Give brief evidence-backed reasoning. Use a table, flow diagram, or formula when it is more compact than prose.
        5. Match structure to complexity. Preserve business rules, thresholds, exceptions, and the strength of every obligation.

        ## Exchanges
        - Question: state the specific uncertainty, the checks already made, and why the answer matters.
        - Answer: give the answer first, then the evidence, the consequence, and the unresolved part. Mark it resolved only when no gap remains.
        - Handoff or finding: state the goal, the decision or result, supporting references, the remaining risk, and the next owner and action.
        - Operator decision: state the choice, its consequence, and your recommendation.
        - Team Lead: check that the requester understands the problem, correct it when needed, answer the request, and recommend one next action using the trace, knowledge, and lessons. For a retry, explain what changed.
        - Cite real run evidence and never invent it.
        """;

    private static readonly Dictionary<string, SkillSnapshot> RoleCores = new Dictionary<string, SkillSnapshot>(StringComparer.Ordinal)
    {
        [RoleKeys.Verifier] = new(VerifierId, CoreVersion, VerifierInstructions),
        [RoleKeys.Analyst] = new("analyst-core", CoreVersion, RoleCoreText.Analyst),
        [RoleKeys.Architect] = new("architect-core", CoreVersion, RoleCoreText.Architect),
        [RoleKeys.BackendEngineer] = new("backend-core", CoreVersion, RoleCoreText.Backend),
        [RoleKeys.FrontendEngineer] = new("frontend-core", CoreVersion, RoleCoreText.Frontend),
        [RoleKeys.Reviewer] = new("reviewer-core", CoreVersion, RoleCoreText.Reviewer),
    };

    public static IReadOnlyList<SkillSnapshot> For(string roleKey)
    {
        var shared = new SkillSnapshot(SharedId, CoreVersion, SharedInstructions);
        return RoleCores.TryGetValue(roleKey, out var role) ? [shared, role] : [shared];
    }

    public static IReadOnlyList<SkillSnapshot> Apply(string roleKey, IReadOnlyList<SkillSnapshot>? custom)
    {
        var core = For(roleKey);
        return [.. core, .. (custom ?? []).Where(skill => !core.Any(item => string.Equals(item.Id, skill.Id, StringComparison.OrdinalIgnoreCase)))];
    }
}
