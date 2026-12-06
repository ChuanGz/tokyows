using TokyoWS.Api.Engine.Defaults;
using TokyoWS.Api.Projects;
using TokyoWS.Engine.Infra;

namespace TokyoWS.Api.Engine;

internal static class EngineStartup
{
    public static async Task StartAsync(WebApplication app, WorkspaceSettings settings, ProjectSession session)
    {
        if (!settings.EngineEnabled || session.Project is not { } project)
        {
            return;
        }

        Directory.CreateDirectory(settings.Runtime.ScratchDirectory);
        Directory.CreateDirectory(settings.Runtime.SandboxRoot);
        Directory.CreateDirectory(settings.Connectors.WorkspacesDirectory);
        WorkspaceDefaults.WriteAll(settings.TeamLeadDirectory, project.TeamLead.Select(document => new TeamLeadFile(document.Name, document.Content)));
        await app.Services.MigrateTokyoEngineAsync(app.Lifetime.ApplicationStopping);
        if (settings.Demo)
        {
            await GoalTrackerDemo.SeedAsync(app.Services, app.Lifetime.ApplicationStopping);
        }
    }
}
