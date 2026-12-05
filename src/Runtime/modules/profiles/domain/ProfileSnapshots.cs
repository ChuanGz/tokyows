using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;

namespace TokyoWS.Runtime.Modules.Profiles.Domain;

internal static class ProfileSnapshots
{
    public static AgentProfileSnapshot ToSnapshot(this AgentProfile profile) => new(
        profile.Id,
        profile.Name,
        profile.RoleKey,
        profile.RoleTitle,
        profile.Provider,
        profile.Model,
        profile.Effort,
        profile.Traits,
        profile.Style,
        profile.Skills,
        ModeName(profile.Permissions.Mode),
        profile.Permissions.AllowedCommands,
        profile.Tools,
        profile.Memory,
        profile.ProfileVersion);

    public static AgentProfile ToProfile(this AgentProfileSnapshot snapshot) => new(
        snapshot.Id,
        snapshot.Name,
        snapshot.RoleKey,
        snapshot.RoleTitle,
        snapshot.Provider,
        snapshot.Model,
        snapshot.Effort,
        snapshot.Traits,
        snapshot.Style,
        snapshot.Skills,
        new AgentPermissions(ParseMode(snapshot.PermissionMode) ?? AccessMode.ReadOnly, snapshot.AllowedCommands),
        snapshot.Tools,
        snapshot.Memory,
        snapshot.ProfileVersion);

    public static AccessMode? ParseMode(string? mode) => mode switch
    {
        null or PermissionModes.ReadOnly => AccessMode.ReadOnly,
        PermissionModes.WorkspaceRun => AccessMode.WorkspaceRun,
        PermissionModes.WorkspaceWrite => AccessMode.WorkspaceWrite,
        _ => null,
    };

    public static string ModeName(AccessMode mode) => mode switch
    {
        AccessMode.WorkspaceRun => PermissionModes.WorkspaceRun,
        AccessMode.WorkspaceWrite => PermissionModes.WorkspaceWrite,
        _ => PermissionModes.ReadOnly,
    };
}
