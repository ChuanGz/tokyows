namespace TokyoWS.Runtime.Contract;

public static class RoleKeys
{
    public const string Analyst = "analyst";
    public const string Architect = "architect";
    public const string BackendEngineer = "backend-engineer";
    public const string FrontendEngineer = "frontend-engineer";
    public const string Verifier = "verifier";
    public const string Reviewer = "reviewer";
    public const string TeamLead = "team-lead";
}

public sealed record AgentDescriptor(
    string Id,
    string Name,
    string RoleKey,
    string RoleTitle,
    string Provider,
    string Model,
    string Effort,
    string ProfileVersion)
{
    public string Label => string.IsNullOrWhiteSpace(Name) ? RoleTitle : $"{Name} · {RoleTitle}";
}

public sealed record RuntimeProblem(string Subject, string Message);

public interface ITeamDirectory
{
    IReadOnlyList<AgentDescriptor> GetTeam();

    AgentDescriptor? FindByRole(string roleKey);

    Task<IReadOnlyList<RuntimeProblem>> ValidateAsync(CancellationToken cancellationToken);

    IReadOnlyList<AgentProfileSnapshot> SeedProfiles();

    IReadOnlyList<SkillSnapshot> SeedSkills();

    IReadOnlyList<RuntimeProblem> CheckProfiles(IReadOnlyList<AgentProfileSnapshot> agents);
}
