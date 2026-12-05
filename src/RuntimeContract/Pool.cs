namespace TokyoWS.Runtime.Contract;

public static class PermissionModes
{
    public const string ReadOnly = "read-only";
    public const string WorkspaceRun = "workspace-run";
    public const string WorkspaceWrite = "workspace-write";

    public static readonly IReadOnlyList<string> All = [ReadOnly, WorkspaceRun, WorkspaceWrite];
}

public sealed record AgentProfileSnapshot(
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
    string PermissionMode,
    IReadOnlyList<string> AllowedCommands,
    IReadOnlyList<string> Tools,
    IReadOnlyList<string> Memory,
    string ProfileVersion,
    string? Tier = null,
    string? MinTier = null,
    string? MaxTier = null)
{
    public string Label => ToDescriptor().Label;

    public AgentDescriptor ToDescriptor() => new(Id, Name, RoleKey, RoleTitle, Provider, Model, Effort, ProfileVersion);
}

public sealed record ProviderStatus(string Provider, bool Available, string? Reason);

public sealed record QuotaWindow(decimal? UsedPercent, DateTimeOffset? ResetsAt);

public sealed record QuotaReading(string Provider, QuotaWindow? FiveHour, QuotaWindow? Weekly, UsageProvenance Provenance, DateTimeOffset CapturedAt, string? Detail);

public interface IProviderPool
{
    IReadOnlyList<string> Providers { get; }

    Task<ProviderStatus> CheckAsync(string provider, CancellationToken cancellationToken);

    Task<QuotaReading> ReadQuotaAsync(string provider, bool refresh, CancellationToken cancellationToken);
}

public sealed record SkillSnapshot(string Id, string Version, string Instructions);
