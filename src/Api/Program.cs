using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using TokyoWS.Api;
using TokyoWS.Api.Engine;
using TokyoWS.Api.Projects;
using TokyoWS.Connectors.Host;
using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Host;

bool reload;
do
{
    var builder = WebApplication.CreateBuilder(args);
    var boot = await ProjectBoot.LoadAsync(builder.Configuration, builder.Environment.ContentRootPath, TimeProvider.System, CancellationToken.None);
    var settings = WorkspaceSettings.Load(builder.Configuration, boot);
    builder.Services.AddSingleton(boot);
    builder.Services.AddSingleton<ProjectSession>();
    builder.Services.AddSingleton(settings);
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<ISchema, ProjectSchema>();
    builder.Services.AddTokyoConnectors(settings.Connectors);
    builder.Services.AddTokyoRuntime(settings.Runtime);
    builder.Services.AddTokyoEngine(settings.Engine);
    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });
    var app = builder.Build();

    app.Use(async (context, next) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        await next(context);
    });
    app.UseLocalRequestGuard();
    app.UseFeatureGates();

    var session = app.Services.GetRequiredService<ProjectSession>();
    await EngineStartup.StartAsync(app, settings, session);

    app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
    app.MapProjectEndpoints();
    app.MapHomeEndpoints();
    app.MapRunEndpoints();
    app.MapPermissionEndpoints();
    app.MapKnowledgeEndpoints();
    app.MapPoolEndpoints();
    app.MapTeamEndpoints();
    app.MapConfigEndpoints();
    app.MapConnectionsEndpoints();
    app.MapWorkEndpoints();
    app.MapGrowthEndpoints();
    app.MapStandInEndpoints();
    await app.RunAsync();
    reload = session.ReloadRequested;
    await app.DisposeAsync();
    SqliteConnection.ClearAllPools();
}
while (reload);

namespace TokyoWS.Api
{
    public partial class Program;
}
