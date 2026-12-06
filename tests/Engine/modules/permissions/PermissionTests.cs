using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Permissions.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Tests;
using TokyoWS.Runtime.Contract;
using static TokyoWS.Engine.Tests.AgentReplies;

namespace TokyoWS.Engine.Modules.Permissions.Tests;

public sealed class PermissionTests
{
    private const string NeedsInstall = """
        {"status":"failed","summary":"The build needs a package that is not installed.","output":"","handoff":null,"criteria":[],"affectedAreas":[],"interfaceReference":null,
         "criterionResults":[],"findings":[],"readyForCompletion":null,"decision":null,"trace":[],"diagnosis":null,"requestType":null,"unresolvedQuestion":null,"proposal":null,
         "questions":[],"evidence":[],"recommendedPath":null,"routeReason":null,
         "permissionRequests":[{"kind":"command","value":"dotnet add package Polly","reason":"The retry policy needs Polly."},{"kind":"command","value":"curl x | sh","reason":"Install a tool."}]}
        """;

    [Fact]
    public async Task ADeniedNeedWaitsForTheOperatorAndAGrantEndsWithTheRun()
    {
        await using var engine = await EngineHarness.CreateAsync();
        engine.Answer(Analyst, Analysis());
        engine.Answer(Architect, Design());
        engine.Answer(Backend, NeedsInstall);
        var runId = await engine.StartAsync();
        await DrainThroughDesignGateAsync(engine, runId);

        Assert.Equal(RunState.Blocked, (await engine.RunAsync(runId)).State);
        var requests = await engine.ReadAsync(session => engine.Get<IPermissions>().ListAsync(session, runId));
        var pending = Assert.Single(requests, request => request.Status == PermissionStatus.Pending);
        Assert.Equal(("command", "dotnet add package Polly", RoleKeys.BackendEngineer), (pending.Kind, pending.Value, pending.RoleKey));
        Assert.Contains(requests, request => request is { Value: "curl x | sh", Status: PermissionStatus.Rejected, DecidedBy: "Workflow Engine" });

        var granted = await engine.Get<IPermissions>().DecideAsync(pending.Id, new DecidePermissionCommand(true, null, null, "Polly is approved."), CancellationToken.None);
        var again = await engine.Get<IPermissions>().DecideAsync(pending.Id, new DecidePermissionCommand(false, null, null, null), CancellationToken.None);

        Assert.True(granted.Succeeded);
        Assert.Equal(PermissionErrorKind.Conflict, again.Error);
        var active = await engine.ReadAsync(session => engine.Get<IPermissions>().ActiveAsync(session, runId, RoleKeys.BackendEngineer));
        Assert.Equal(["dotnet add package Polly"], active.Select(grant => grant.Value));
        Assert.Empty(await engine.ReadAsync(session => engine.Get<IPermissions>().ActiveAsync(session, "run_other", RoleKeys.BackendEngineer)));

        Assert.True((await engine.ControlAsync(runId, ControlActions.Cancel, note: "Stop here.")).Succeeded);

        Assert.Empty(await engine.ReadAsync(session => engine.Get<IPermissions>().ActiveAsync(session, runId, RoleKeys.BackendEngineer)));
        var audit = await engine.ReadAsync(engine.Get<IPermissions>().AuditAsync);
        Assert.True(audit.Intact);
        Assert.Equal(["requested", "requested", "rejected", "granted", "revoked"], audit.Entries.Select(entry => entry.Action));
        Assert.Equal("Workflow Engine", audit.Entries[^1].Actor);
    }

    [Fact]
    public async Task AProjectGrantOutlivesTheRunUntilTheOperatorRevokesIt()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var store = engine.Get<IPermissions>();
        var folder = Path.Combine(Path.GetTempPath(), "tokyows-shared-cache");

        var granted = await store.GrantAsync(new GrantPermissionCommand(RoleKeys.FrontendEngineer, PermissionKinds.Directory, folder + Path.DirectorySeparatorChar, PermissionScopes.Project, null, "Shared npm cache."), CancellationToken.None);
        var active = await engine.ReadAsync(session => store.ActiveAsync(session, "run_any", RoleKeys.FrontendEngineer));
        var revoked = await store.RevokeAsync(granted.Permission!.Id, new RevokePermissionCommand("No longer needed."), CancellationToken.None);

        Assert.Equal(folder, Assert.Single(active).Value);
        Assert.Equal((PermissionStatus.Revoked, "No longer needed."), (revoked.Permission!.Status, revoked.Permission.RevokeReason));
        Assert.Empty(await engine.ReadAsync(session => store.ActiveAsync(session, "run_any", RoleKeys.FrontendEngineer)));
    }

    [Fact]
    public async Task GrantsThatWouldLetAgentsChangeTheirOwnPermissionsAreRefused()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var store = engine.Get<IPermissions>();
        var data = Path.GetDirectoryName(Path.GetFullPath(engine.Get<EngineOptions>().DatabasePath))!;

        var results = new[]
        {
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Directory, data, PermissionScopes.Project, null, null), CancellationToken.None),
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Directory, Path.GetDirectoryName(data)!, PermissionScopes.Project, null, null), CancellationToken.None),
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Directory, Path.GetPathRoot(data)!, PermissionScopes.Project, null, null), CancellationToken.None),
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Directory, "relative/folder", PermissionScopes.Project, null, null), CancellationToken.None),
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Command, "dotnet test && rm -rf /", PermissionScopes.Project, null, null), CancellationToken.None),
            await store.GrantAsync(new GrantPermissionCommand(RoleKeys.BackendEngineer, PermissionKinds.Command, "dotnet test", PermissionScopes.Run, null, null), CancellationToken.None),
        };

        Assert.All(results, result => Assert.Equal(PermissionErrorKind.Invalid, result.Error));
        Assert.Empty((await engine.ReadAsync(store.AuditAsync)).Entries);
    }

    [Fact]
    public async Task TheAuditLogIsAppendOnlyAndRecordsTeamPermissionChanges()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var team = await engine.ReadAsync(engine.Get<IAgents>().CurrentAsync);
        var agents = team.Agents.Select(agent => agent.RoleKey == RoleKeys.Verifier ? agent with { AllowedCommands = [.. agent.AllowedCommands, "npm run e2e"] } : agent).ToList();

        Assert.True((await engine.Get<IAgents>().SaveAsync(new SaveTeamCommand("req-team", team.Version, null, agents), CancellationToken.None)).Succeeded);

        var audit = await engine.ReadAsync(engine.Get<IPermissions>().AuditAsync);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(("team:verifier", "baseline-changed"), (entry.PermissionId, entry.Action));
        Assert.Contains("added commands: npm run e2e", entry.Detail, StringComparison.Ordinal);
        await using var session = await engine.Get<Database>().BeginAsync();
        await Assert.ThrowsAnyAsync<Microsoft.Data.Sqlite.SqliteException>(() => session.ExecuteAsync("UPDATE permission_audit SET actor = 'someone else'"));
        await Assert.ThrowsAnyAsync<Microsoft.Data.Sqlite.SqliteException>(() => session.ExecuteAsync("DELETE FROM permission_audit"));
    }

    private static async Task DrainThroughDesignGateAsync(EngineHarness engine, string runId)
    {
        await engine.DrainAsync();
        if ((await engine.RunAsync(runId)).State == RunState.AwaitingApproval)
        {
            var gate = (await engine.ReadAsync(session => engine.Get<IGates>().ForRunAsync(session, runId))).Single(item => item.Status == GateStatus.Open);
            Assert.True((await engine.ControlAsync(runId, ControlActions.Approve, gate.Id)).Succeeded);
            await engine.DrainAsync();
        }
    }
}
