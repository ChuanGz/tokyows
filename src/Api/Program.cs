using System.Text.Json;
using System.Text.Json.Serialization;
using TokyoWS.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<WorkbenchStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(WorkflowSamples.Load());
builder.Services.AddSingleton<WorkflowRuns>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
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

app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapWorkflowPlayground();
app.MapHomeDashboard();
app.MapFlowEditor();
app.MapTeamBoard();
app.MapPoolBoard();
app.MapOfficeBoard();
app.MapGrowthBoard();
await app.RunAsync();

namespace TokyoWS.Api
{
    public partial class Program;
}
