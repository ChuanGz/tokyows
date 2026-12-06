using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Permissions.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Permissions.Domain;

internal sealed class Permissions(Database database, EngineOptions options, IEventBus events, TimeProvider clock) : IPermissions, IEventListener<RunStateChanged>
{
    private const string Columns = "id, run_id, attempt_id, role_key, agent_label, kind, value, reason, scope, status, requested_by, requested_at, decided_by, decided_at, decision_note, revoked_by, revoked_at, revoke_reason";

    private const string GenesisHash = "genesis";

    private const int MaxCommandLength = 200;

    private static readonly SearchValues<char> ShellOperators = SearchValues.Create("&|;`<>()\n\r");

    public async Task<PermissionRecord> RequestAsync(DbSession session, PermissionNeedDraft draft)
    {
        var value = Normalize(draft.Kind, draft.Value);
        var pending = await session.SingleAsync(
            $"SELECT {Columns} FROM permission_grants WHERE run_id = @RunId AND role_key = @RoleKey AND kind = @Kind AND value = @Value AND status = 'Pending'",
            Map,
            new { draft.RunId, draft.RoleKey, draft.Kind, Value = value });
        if (pending is not null)
        {
            return pending;
        }

        var id = Ids.New("prm");
        var now = clock.GetUtcNow();
        var problem = Problem(draft.Kind, value);
        await session.ExecuteAsync(
            $"""
            INSERT INTO permission_grants ({Columns})
            VALUES (@Id, @RunId, @AttemptId, @RoleKey, @AgentLabel, @Kind, @Value, @Reason, @Scope, @Status, @RequestedBy, @Now, @DecidedBy, @DecidedAt, @Note, NULL, NULL, NULL)
            """,
            new
            {
                Id = id,
                draft.RunId,
                draft.AttemptId,
                draft.RoleKey,
                draft.AgentLabel,
                draft.Kind,
                Value = value,
                Reason = Prose.Sentence(draft.Reason),
                Scope = PermissionScopes.Run,
                Status = problem is null ? PermissionStatus.Pending : PermissionStatus.Rejected,
                RequestedBy = draft.AgentLabel,
                Now = now,
                DecidedBy = problem is null ? null : Labels.WorkflowEngine,
                DecidedAt = problem is null ? (DateTimeOffset?)null : now,
                Note = problem,
            });
        await AppendAsync(session, id, "requested", draft.AgentLabel, $"{draft.RoleKey} asked for {draft.Kind} '{value}': {draft.Reason}");
        if (problem is not null)
        {
            await AppendAsync(session, id, "rejected", Labels.WorkflowEngine, problem);
        }

        await PublishAsync(session, draft.RunId, id, problem is null ? "requested" : "rejected", draft.RoleKey, draft.Kind, value, draft.AgentLabel);
        return (await GetAsync(session, id))!;
    }

    public Task<IReadOnlyList<PermissionRecord>> ActiveAsync(DbSession session, string runId, string roleKey) =>
        session.QueryAsync(
            $"SELECT {Columns} FROM permission_grants WHERE status = 'Granted' AND role_key = @RoleKey AND (scope = 'project' OR run_id = @RunId) ORDER BY decided_at, id",
            Map,
            new { RunId = runId, RoleKey = roleKey });

    public Task<IReadOnlyList<PermissionRecord>> ListAsync(DbSession session, string? runId) =>
        runId is null
            ? session.QueryAsync($"SELECT {Columns} FROM permission_grants ORDER BY requested_at DESC, id DESC", Map)
            : session.QueryAsync(
                $"SELECT {Columns} FROM permission_grants WHERE run_id = @RunId OR (scope = 'project' AND status = 'Granted') ORDER BY requested_at DESC, id DESC",
                Map,
                new { RunId = runId });

    public async Task<PermissionAudit> AuditAsync(DbSession session)
    {
        var rows = await session.QueryAsync(
            "SELECT sequence, permission_id, action, actor, detail, at, previous_hash, hash FROM permission_audit ORDER BY sequence",
            reader => (Entry: new PermissionAuditRecord(reader.Number("sequence"), reader.Required("permission_id"), reader.Required("action"), reader.Required("actor"), reader.Required("detail"), reader.Time("at"), reader.Required("hash")), Previous: reader.Required("previous_hash")));
        var expected = GenesisHash;
        var intact = true;
        foreach (var (entry, previous) in rows)
        {
            intact &= previous == expected && entry.Hash == Hash(previous, entry.PermissionId, entry.Action, entry.Actor, entry.Detail, entry.At);
            expected = entry.Hash;
        }

        return new PermissionAudit(rows.Select(row => row.Entry).ToList(), intact);
    }

    public async Task<PermissionResult> GrantAsync(GrantPermissionCommand command, CancellationToken cancellationToken)
    {
        var value = Normalize(command.Kind, command.Value);
        var problem = string.IsNullOrWhiteSpace(command.RoleKey)
            ? "Name the role that receives the permission."
            : Problem(command.Kind, value) ?? ScopeProblem(command.Scope, command.RunId);
        if (problem is not null)
        {
            return PermissionResult.Fail(PermissionErrorKind.Invalid, problem);
        }

        await using var session = await database.BeginAsync(cancellationToken);
        var id = Ids.New("prm");
        var now = clock.GetUtcNow();
        var actor = options.OperatorLabel;
        await session.ExecuteAsync(
            $"""
            INSERT INTO permission_grants ({Columns})
            VALUES (@Id, @RunId, NULL, @RoleKey, @RoleKey, @Kind, @Value, @Reason, @Scope, 'Granted', @Actor, @Now, @Actor, @Now, @Note, NULL, NULL, NULL)
            """,
            new { Id = id, RunId = command.Scope == PermissionScopes.Run ? command.RunId : null, RoleKey = command.RoleKey.Trim(), command.Kind, Value = value, Reason = "Granted by the operator without a request.", command.Scope, Actor = actor, Now = now, command.Note });
        await AppendAsync(session, id, "granted", actor, $"{command.RoleKey} may use {command.Kind} '{value}' for the {command.Scope}. {command.Note}".Trim());
        await PublishAsync(session, command.RunId, id, "granted", command.RoleKey, command.Kind, value, actor);
        var record = (await GetAsync(session, id))!;
        await session.CommitAsync();
        return PermissionResult.Ok(record, "Permission granted.");
    }

    public async Task<PermissionResult> DecideAsync(string permissionId, DecidePermissionCommand command, CancellationToken cancellationToken)
    {
        await using var session = await database.BeginAsync(cancellationToken);
        var request = await GetAsync(session, permissionId);
        if (request is null)
        {
            return PermissionResult.Fail(PermissionErrorKind.NotFound, "No such permission request.");
        }

        if (request.Status != PermissionStatus.Pending)
        {
            return PermissionResult.Fail(PermissionErrorKind.Conflict, $"This request is already {request.Status.ToString().ToLowerInvariant()}.");
        }

        var value = string.IsNullOrWhiteSpace(command.Value) ? request.Value : Normalize(request.Kind, command.Value);
        var scope = string.IsNullOrWhiteSpace(command.Scope) ? PermissionScopes.Run : command.Scope.Trim();
        if (command.Grant && (Problem(request.Kind, value) ?? ScopeProblem(scope, request.RunId)) is { } problem)
        {
            return PermissionResult.Fail(PermissionErrorKind.Invalid, problem);
        }

        var actor = options.OperatorLabel;
        var status = command.Grant ? PermissionStatus.Granted : PermissionStatus.Rejected;
        await session.ExecuteAsync(
            "UPDATE permission_grants SET status = @Status, value = @Value, scope = @Scope, decided_by = @Actor, decided_at = @Now, decision_note = @Note WHERE id = @Id AND status = 'Pending'",
            new { Id = permissionId, Status = status, Value = value, Scope = scope, Actor = actor, Now = clock.GetUtcNow(), command.Note });
        var action = command.Grant ? "granted" : "rejected";
        await AppendAsync(session, permissionId, action, actor, command.Grant ? $"{request.RoleKey} may use {request.Kind} '{value}' for the {scope}. {command.Note}".Trim() : command.Note ?? "Rejected.");
        await PublishAsync(session, request.RunId, permissionId, action, request.RoleKey, request.Kind, value, actor);
        var record = (await GetAsync(session, permissionId))!;
        await session.CommitAsync();
        return PermissionResult.Ok(record, command.Grant ? "Permission granted." : "Permission rejected.");
    }

    public async Task<PermissionResult> RevokeAsync(string permissionId, RevokePermissionCommand command, CancellationToken cancellationToken)
    {
        await using var session = await database.BeginAsync(cancellationToken);
        var grant = await GetAsync(session, permissionId);
        if (grant is null)
        {
            return PermissionResult.Fail(PermissionErrorKind.NotFound, "No such permission.");
        }

        if (grant.Status != PermissionStatus.Granted)
        {
            return PermissionResult.Fail(PermissionErrorKind.Conflict, "Only a granted permission can be revoked.");
        }

        await RevokeAsync(session, grant, options.OperatorLabel, string.IsNullOrWhiteSpace(command.Reason) ? "Revoked by the operator." : command.Reason.Trim());
        var record = (await GetAsync(session, permissionId))!;
        await session.CommitAsync();
        return PermissionResult.Ok(record, "Permission revoked.");
    }

    public Task RecordBaselineChangeAsync(DbSession session, string roleKey, string detail, string actor) =>
        AppendAsync(session, $"team:{roleKey}", "baseline-changed", actor, detail);

    public async Task HandleAsync(DbSession session, RunStateChanged engineEvent)
    {
        if (!RunStates.IsFinal(engineEvent.To))
        {
            return;
        }

        foreach (var grant in await session.QueryAsync($"SELECT {Columns} FROM permission_grants WHERE run_id = @RunId AND scope = 'run' AND status IN ('Granted', 'Pending')", Map, new { engineEvent.RunId }))
        {
            if (grant.Status == PermissionStatus.Granted)
            {
                await RevokeAsync(session, grant, Labels.WorkflowEngine, $"The run ended ({engineEvent.To}).");
                continue;
            }

            await session.ExecuteAsync(
                "UPDATE permission_grants SET status = 'Rejected', decided_by = @Actor, decided_at = @Now, decision_note = @Note WHERE id = @Id",
                new { grant.Id, Actor = Labels.WorkflowEngine, Now = clock.GetUtcNow(), Note = "The run ended before the operator decided." });
            await AppendAsync(session, grant.Id, "expired", Labels.WorkflowEngine, "The run ended before the operator decided.");
        }
    }

    internal string? Problem(string kind, string value) => kind switch
    {
        PermissionKinds.Command when value.Length == 0 || value.Length > MaxCommandLength => $"A command must have 1 to {MaxCommandLength} characters.",
        PermissionKinds.Command when value.AsSpan().IndexOfAny(ShellOperators) >= 0 || value.Contains("$(", StringComparison.Ordinal) => "A command cannot contain shell operators. Grant each plain command on its own.",
        PermissionKinds.Command => null,
        PermissionKinds.Directory when !Path.IsPathFullyQualified(value) => "A folder must be an absolute path.",
        PermissionKinds.Directory when string.Equals(Path.GetPathRoot(value), value, StringComparison.OrdinalIgnoreCase) => "A whole drive cannot be granted.",
        PermissionKinds.Directory when Overlaps(value, DataDirectory) => "The folder holding the project database cannot be granted, so agents can never change their own permissions or decisions.",
        PermissionKinds.Directory => null,
        _ => "The kind must be 'command' or 'directory'.",
    };

    private string DataDirectory => Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(options.DatabasePath)) ?? options.DatabasePath);

    private static string? ScopeProblem(string scope, string? runId) => scope switch
    {
        PermissionScopes.Project => null,
        PermissionScopes.Run when string.IsNullOrWhiteSpace(runId) => "A run permission needs the run it belongs to.",
        PermissionScopes.Run => null,
        _ => "The scope must be 'run' or 'project'.",
    };

    private static bool Overlaps(string first, string second)
    {
        static string Folder(string path) => Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Folder(first).StartsWith(Folder(second), comparison) || Folder(second).StartsWith(Folder(first), comparison);
    }

    private static string Normalize(string kind, string value)
    {
        var trimmed = value.Trim();
        return kind == PermissionKinds.Directory && Path.IsPathFullyQualified(trimmed) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed)) : trimmed;
    }

    private async Task RevokeAsync(DbSession session, PermissionRecord grant, string actor, string reason)
    {
        await session.ExecuteAsync(
            "UPDATE permission_grants SET status = 'Revoked', revoked_by = @Actor, revoked_at = @Now, revoke_reason = @Reason WHERE id = @Id AND status = 'Granted'",
            new { grant.Id, Actor = actor, Now = clock.GetUtcNow(), Reason = reason });
        await AppendAsync(session, grant.Id, "revoked", actor, reason);
        await PublishAsync(session, grant.RunId, grant.Id, "revoked", grant.RoleKey, grant.Kind, grant.Value, actor);
    }

    private async Task AppendAsync(DbSession session, string permissionId, string action, string actor, string detail)
    {
        var previous = await session.ScalarAsync<string>("SELECT hash FROM permission_audit ORDER BY sequence DESC LIMIT 1") ?? GenesisHash;
        var at = clock.GetUtcNow();
        await session.ExecuteAsync(
            "INSERT INTO permission_audit (permission_id, action, actor, detail, at, previous_hash, hash) VALUES (@PermissionId, @Action, @Actor, @Detail, @At, @Previous, @Hash)",
            new { PermissionId = permissionId, Action = action, Actor = actor, Detail = detail, At = at, Previous = previous, Hash = Hash(previous, permissionId, action, actor, detail, at) });
    }

    private static string Hash(string previous, string permissionId, string action, string actor, string detail, DateTimeOffset at)
    {
        var text = string.Join('\u001f', previous, permissionId, action, actor, detail, at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private Task PublishAsync(DbSession session, string? runId, string permissionId, string action, string roleKey, string kind, string value, string actor) =>
        string.IsNullOrWhiteSpace(runId)
            ? Task.CompletedTask
            : events.PublishAsync(session, new PermissionChanged(runId, permissionId, action, roleKey, kind, value, actor));

    private static Task<PermissionRecord?> GetAsync(DbSession session, string id) =>
        session.SingleAsync($"SELECT {Columns} FROM permission_grants WHERE id = @Id", Map, new { Id = id });

    private static PermissionRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Text("run_id"),
        reader.Text("attempt_id"),
        reader.Required("role_key"),
        reader.Required("agent_label"),
        reader.Required("kind"),
        reader.Required("value"),
        reader.Required("reason"),
        reader.Required("scope"),
        Enum.Parse<PermissionStatus>(reader.Required("status")),
        reader.Required("requested_by"),
        reader.Time("requested_at"),
        reader.Text("decided_by"),
        reader.NullableTime("decided_at"),
        reader.Text("decision_note"),
        reader.Text("revoked_by"),
        reader.NullableTime("revoked_at"),
        reader.Text("revoke_reason"));
}
