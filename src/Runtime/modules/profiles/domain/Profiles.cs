using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Profiles.Contract;

namespace TokyoWS.Runtime.Modules.Profiles.Domain;

internal sealed class Profiles : IProfiles
{
    private readonly RuntimeOptions options;

    public Profiles(RuntimeOptions options)
    {
        this.options = options;
        (TeamVersion, All) = TeamFile.Parse(options.TeamJson);
        if (options.UseScriptedProfiles)
        {
            All = All.Select(agent => agent with { Provider = "scripted", Model = "goal-tracker-demo", Tools = [] }).ToList();
        }
    }

    public string TeamVersion { get; }

    public IReadOnlyList<AgentProfile> All { get; }

    public AgentProfile? FindByRole(string roleKey) =>
        All.FirstOrDefault(agent => string.Equals(agent.RoleKey, roleKey, StringComparison.OrdinalIgnoreCase));

    public AgentProfile? Resolve(AgentProfileSnapshot? snapshot, string roleKey) => snapshot?.ToProfile() ?? FindByRole(roleKey);

    public IReadOnlyList<(string Path, string? Content)> ReadMemory(AgentProfile profile) =>
        profile.Memory
            .Select(relative =>
            {
                var path = Path.GetFullPath(Path.Combine(options.RootDirectory, relative));
                return (relative, File.Exists(path) ? File.ReadAllText(path) : null);
            })
            .ToList();
}
