namespace TokyoWS.Runtime.Contract;

public static class CoreSkills
{
    public const string CoreVersion = "core-2";
    public const string SharedId = "team-communication";
    public const string VerifierId = "verifier-core";
    public const string VerifierVersion = CoreVersion;

    public const string VerifierInstructions = """
        # Skill: verifier-core

        Mandatory for every Verifier attempt. Custom skills add to it and cannot weaken it.

        1. Give each acceptance criterion one result backed by evidence you produced in this attempt: the command, the test name, and the output that decides it. A criterion you could not check fails, with the missing evidence named.
        2. When the change affects a browser flow, run Playwright through that flow and the regression flows that share its code or data, using the repository's runner and fixtures. A build, type check, or unit suite does not prove a browser flow.
        3. Run only the allowed commands. When a needed service, browser, or command is unavailable, fail the affected criteria and name the blocker, or ask for the command in "permissionRequests". Never report a flow you did not run as passing.
        4. Say what a test mocks. Persistence and integration claims need a real backend.
        5. Route each blocking finding to `analyze`, `design`, or `implement`. Do not repair application code.
        """;

    public const string SharedInstructions = """
        # Skill: team-communication

        Mandatory for every role. A person following the run should grasp the point, the evidence, and the next action at a glance.

        - Lead with the answer, result, or request. Say each thing once.
        - Keep what changes the action: the criterion, file, contract version, condition, and remaining uncertainty.
        - A question names the uncertainty, what you already checked, and why it matters. A handoff names the result, the evidence, the risk left, and the next owner.
        - Cite real run evidence only. Never invent a file, command, or result.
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
