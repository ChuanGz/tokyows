using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Permissions.Contract;

public static class PermissionScopes
{
    public const string Run = "run";

    public const string Project = "project";
}

public enum PermissionStatus
{
    Pending,
    Granted,
    Rejected,
    Revoked,
}

public sealed record PermissionRecord(
    string Id,
    string? RunId,
    string? AttemptId,
    string RoleKey,
    string AgentLabel,
    string Kind,
    string Value,
    string Reason,
    string Scope,
    PermissionStatus Status,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionNote,
    string? RevokedBy,
    DateTimeOffset? RevokedAt,
    string? RevokeReason);

public sealed record PermissionAuditRecord(long Sequence, string PermissionId, string Action, string Actor, string Detail, DateTimeOffset At, string Hash);

public sealed record PermissionNeedDraft(string RunId, string AttemptId, string RoleKey, string AgentLabel, string Kind, string Value, string Reason);

public sealed record GrantPermissionCommand(string RoleKey, string Kind, string Value, string Scope, string? RunId, string? Note);

public sealed record DecidePermissionCommand(bool Grant, string? Scope, string? Value, string? Note);

public sealed record RevokePermissionCommand(string? Reason);

public enum PermissionErrorKind
{
    Invalid,
    NotFound,
    Conflict,
}

public sealed record PermissionResult(bool Succeeded, PermissionRecord? Permission, string Message, PermissionErrorKind? Error)
{
    public static PermissionResult Ok(PermissionRecord permission, string message) => new(true, permission, message, null);

    public static PermissionResult Fail(PermissionErrorKind error, string message) => new(false, null, message, error);
}

public sealed record PermissionAudit(IReadOnlyList<PermissionAuditRecord> Entries, bool Intact);

public interface IPermissions
{
    Task<PermissionRecord> RequestAsync(DbSession session, PermissionNeedDraft draft);

    Task<IReadOnlyList<PermissionRecord>> ActiveAsync(DbSession session, string runId, string roleKey);

    Task<IReadOnlyList<PermissionRecord>> ListAsync(DbSession session, string? runId);

    Task<PermissionAudit> AuditAsync(DbSession session);

    Task<PermissionResult> GrantAsync(GrantPermissionCommand command, CancellationToken cancellationToken);

    Task<PermissionResult> DecideAsync(string permissionId, DecidePermissionCommand command, CancellationToken cancellationToken);

    Task<PermissionResult> RevokeAsync(string permissionId, RevokePermissionCommand command, CancellationToken cancellationToken);

    Task RecordBaselineChangeAsync(DbSession session, string roleKey, string detail, string actor);
}

public sealed record PermissionChanged(string RunId, string PermissionId, string Action, string RoleKey, string Kind, string Value, string ActorLabel) : IEngineEvent
{
    public string Type => "permissions.changed";
}
