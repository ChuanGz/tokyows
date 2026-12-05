using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Profiles.Contract;

namespace TokyoWS.Runtime.Modules.Profiles.Domain;

internal static class TeamFile
{
    public static (string TeamVersion, IReadOnlyList<AgentProfile> Agents) Load(string path)
    {
        var json = File.ReadAllText(path);
        var document = JsonSerializer.Deserialize<TeamDocument>(json, RuntimeJson.Options)
            ?? throw new InvalidOperationException($"Team file '{path}' is empty.");

        var agents = new List<AgentProfile>();
        foreach (var agent in document.Agents ?? [])
        {
            var raw = JsonSerializer.Serialize(agent, RuntimeJson.Options);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..8].ToLowerInvariant();
            agents.Add(new AgentProfile(
                Require(agent.Id, "id"),
                agent.Role == RoleKeys.TeamLead ? agent.Name ?? string.Empty : Require(agent.Name, "name"),
                Require(agent.Role, "role"),
                agent.RoleTitle ?? agent.Role!,
                Require(agent.Provider, "provider"),
                Require(agent.Model, "model"),
                agent.Effort ?? "medium",
                agent.Traits ?? string.Empty,
                agent.Style ?? string.Empty,
                agent.Skills ?? [],
                new AgentPermissions(ParseMode(agent.Permissions?.Mode), agent.Permissions?.AllowedCommands ?? []),
                agent.Tools ?? [],
                agent.Memory ?? [],
                $"{document.Version ?? "unversioned"}+{hash}"));
        }

        return (document.Version ?? "unversioned", agents);
    }

    private static string Require(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Team file: an Agent is missing '{field}'.") : value;

    private static AccessMode ParseMode(string? mode) => mode switch
    {
        null or "read-only" => AccessMode.ReadOnly,
        "workspace-run" => AccessMode.WorkspaceRun,
        "workspace-write" => AccessMode.WorkspaceWrite,
        _ => throw new InvalidOperationException($"Team file: unknown permission mode '{mode}'."),
    };

    private sealed record TeamDocument(string? Version, List<AgentDocument>? Agents);

    private sealed record AgentDocument(
        string? Id,
        string? Name,
        string? Role,
        string? RoleTitle,
        string? Provider,
        string? Model,
        string? Effort,
        string? Traits,
        string? Style,
        List<string>? Skills,
        PermissionDocument? Permissions,
        List<string>? Tools,
        List<string>? Memory);

    private sealed record PermissionDocument(string? Mode, List<string>? AllowedCommands);
}
