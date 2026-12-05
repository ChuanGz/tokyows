using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Profiles.Contract;

public enum AccessMode
{
    ReadOnly,
    WorkspaceRun,
    WorkspaceWrite,
}

public sealed record AgentPermissions(AccessMode Mode, IReadOnlyList<string> AllowedCommands);

public sealed record AgentProfile(
    string Id,
    string Name,
    string RoleKey,
    string RoleTitle,
    string Provider,
    string Model,
    string Effort,
    string Traits,
    string Style,
    IReadOnlyList<string> Skills,
    AgentPermissions Permissions,
    IReadOnlyList<string> Tools,
    IReadOnlyList<string> Memory,
    string ProfileVersion)
{
    public string Label => ToDescriptor().Label;

    public AgentDescriptor ToDescriptor() => new(Id, Name, RoleKey, RoleTitle, Provider, Model, Effort, ProfileVersion);
}

public interface IProfiles
{
    string TeamVersion { get; }

    IReadOnlyList<AgentProfile> All { get; }

    AgentProfile? FindByRole(string roleKey);

    IReadOnlyList<(string Path, string? Content)> ReadMemory(AgentProfile profile);

    AgentProfile? Resolve(AgentProfileSnapshot? snapshot, string roleKey);
}
