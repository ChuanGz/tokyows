using System.Text.Json.Serialization;
using TokyoWS.Api;
using TokyoWS.Api.Engine;
using TokyoWS.Connectors.Host;
using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Host;

var builder = WebApplication.CreateBuilder(args);
var settings = WorkspaceSettings.Load(builder.Configuration);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<WorkbenchStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(WorkflowSamples.Load());
builder.Services.AddSingleton<WorkflowRuns>();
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
    try
    {
        await next(context);
    }
    catch (StorageUnavailableException)
    {
        await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Stored work is temporarily unavailable. Try again.").ExecuteAsync(context);
    }
});
app.UseFeatureGates();

await EngineStartup.StartAsync(app, settings);

app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapWorkflowPlayground();
app.MapHomeEndpoints();
app.MapRunEndpoints();
app.MapKnowledgeEndpoints();
app.MapPoolEndpoints();
app.MapTeamEndpoints();
app.MapConfigEndpoints();
app.MapConnectionsEndpoints();
app.MapWorkEndpoints();
app.MapGrowthEndpoints();
app.MapStandInEndpoints();
await app.RunAsync();

namespace TokyoWS.Api
{
    public partial class Program;
}
