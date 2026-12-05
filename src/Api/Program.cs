using TokyoWS.Api;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    await next(context);
});

app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapGoalWorkflow(GoalSamples.Load(), app.Configuration);
app.Run();

namespace TokyoWS.Api
{
    public partial class Program;
}
