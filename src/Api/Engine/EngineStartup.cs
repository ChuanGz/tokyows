using TokyoWS.Api.Engine.Defaults;
using TokyoWS.Engine.Infra;

namespace TokyoWS.Api.Engine;

internal static class EngineStartup
{
    public static async Task StartAsync(WebApplication app, WorkspaceSettings settings)
    {
        if (!settings.EngineEnabled)
        {
            return;
        }

        WorkspaceDefaults.WriteMissing(settings.Defaults.Files);
        Directory.CreateDirectory(settings.Runtime.ScratchDirectory);
        Directory.CreateDirectory(settings.Runtime.SandboxRoot);
        Directory.CreateDirectory(settings.Connectors.WorkspacesDirectory);
        await app.Services.MigrateTokyoEngineAsync(app.Lifetime.ApplicationStopping);
        if (settings.Demo)
        {
            await GoalTrackerDemo.SeedAsync(app.Services, app.Lifetime.ApplicationStopping);
        }
    }
}
