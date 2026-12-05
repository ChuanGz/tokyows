using System.Globalization;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Crew.Contract;

public sealed record TeamVersion(long Version, DateTimeOffset CreatedAt, string Actor, string? Notes, IReadOnlyList<AgentProfileSnapshot> Agents)
{
    public string Key => Version.ToString(CultureInfo.InvariantCulture);

    public AgentProfileSnapshot? FindByRole(string roleKey) =>
        Agents.FirstOrDefault(agent => string.Equals(agent.RoleKey, roleKey, StringComparison.OrdinalIgnoreCase));

    public string LabelFor(string roleKey) => FindByRole(roleKey)?.Label ?? roleKey;
}

public sealed record TeamView(TeamVersion Current, IReadOnlyList<string> Problems, IReadOnlyList<TeamVersionSummary> History);

public sealed record TeamVersionSummary(long Version, DateTimeOffset CreatedAt, string Actor, string? Notes, int AgentCount);

public sealed record SaveTeamCommand(string RequestId, long ExpectedVersion, string? Notes, IReadOnlyList<AgentProfileSnapshot> Agents);

public interface IAgents
{
    TeamVersion Latest { get; }

    Task<TeamVersion> CurrentAsync(DbSession session);

    Task<TeamVersion> PinnedAsync(DbSession session, string teamVersion);

    Task<TeamView> ViewAsync(DbSession session);

    Task<IReadOnlyList<string>> ProblemsAsync(DbSession session, IReadOnlyList<AgentProfileSnapshot> agents);

    Task<VersionResult<TeamVersion>> SaveAsync(SaveTeamCommand command, CancellationToken cancellationToken);
}
