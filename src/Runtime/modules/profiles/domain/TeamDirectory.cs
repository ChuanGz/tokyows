using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;
using TokyoWS.Runtime.Modules.Tools.Contract;

namespace TokyoWS.Runtime.Modules.Profiles.Domain;

internal sealed class TeamDirectory(IProfiles profiles, IModelGateway models, ISkillLibrary skills, IAnalysisTools tools, RuntimeOptions options) : ITeamDirectory
{
    public IReadOnlyList<AgentDescriptor> GetTeam() => profiles.All.Select(profile => profile.ToDescriptor()).ToList();

    public AgentDescriptor? FindByRole(string roleKey) => profiles.FindByRole(roleKey)?.ToDescriptor();

    public IReadOnlyList<AgentProfileSnapshot> SeedProfiles() => profiles.All.Select(profile => profile.ToSnapshot()).ToList();

    public IReadOnlyList<SkillSnapshot> SeedSkills() =>
        Directory.Exists(options.SkillsDirectory)
            ? Directory.EnumerateFiles(options.SkillsDirectory, "*.md").Order(StringComparer.Ordinal)
                .Select(path => new SkillSnapshot(Path.GetFileNameWithoutExtension(path), "file", File.ReadAllText(path)))
                .ToList()
            : [];

    public IReadOnlyList<RuntimeProblem> CheckProfiles(IReadOnlyList<AgentProfileSnapshot> agents)
    {
        var problems = new List<RuntimeProblem>();
        foreach (var agent in agents)
        {
            if (ProfileSnapshots.ParseMode(agent.PermissionMode) is null)
            {
                problems.Add(new RuntimeProblem(agent.Label, $"Permission mode '{agent.PermissionMode}' is not one of {string.Join(", ", PermissionModes.All)}."));
            }

            foreach (var tool in agent.Tools.Where(tool => !tools.Exists(tool)))
            {
                problems.Add(new RuntimeProblem(agent.Label, $"Analysis tool '{tool}' is not supported."));
            }

            foreach (var memory in agent.Memory.Where(memory => !MemoryExists(memory)))
            {
                problems.Add(new RuntimeProblem(agent.Label, $"Memory file '{memory}' was not found inside the workspace."));
            }
        }

        return problems;
    }

    public async Task<IReadOnlyList<RuntimeProblem>> ValidateAsync(CancellationToken cancellationToken)
    {
        var problems = new List<RuntimeProblem>();
        foreach (var duplicate in profiles.All.GroupBy(profile => profile.RoleKey).Where(group => group.Count() > 1))
        {
            problems.Add(new RuntimeProblem(duplicate.Key, "More than one Agent has this role. Each role needs exactly one Agent."));
        }

        foreach (var profile in profiles.All)
        {
            var availability = await models.CheckAsync(profile.Provider, cancellationToken);
            if (availability is not null)
            {
                problems.Add(new RuntimeProblem(profile.Label, availability));
            }

            foreach (var missing in skills.Missing(profile.Skills))
            {
                problems.Add(new RuntimeProblem(profile.Label, $"Skill '{missing}' was not found."));
            }

            foreach (var tool in profile.Tools.Where(tool => !tools.Exists(tool)))
            {
                problems.Add(new RuntimeProblem(profile.Label, $"Analysis tool '{tool}' is not supported."));
            }

            foreach (var (path, content) in profiles.ReadMemory(profile).Where(memory => memory.Content is null))
            {
                problems.Add(new RuntimeProblem(profile.Label, $"Memory file '{path}' was not found."));
            }
        }

        return problems;
    }

    private bool MemoryExists(string relative)
    {
        var root = Path.GetFullPath(options.RootDirectory);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var inside = full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return inside && File.Exists(full);
    }
}
