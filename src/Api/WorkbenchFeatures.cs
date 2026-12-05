namespace TokyoWS.Api;

internal static class WorkbenchFeatures
{
    public static bool Enabled(IConfiguration configuration, string feature) =>
        bool.TryParse(configuration["Features:" + feature], out var enabled) && enabled;

    public static RouteGroupBuilder Feature(this WebApplication app, string route, string name)
    {
        var group = app.MapGroup(route);
        group.AddEndpointFilter(async (context, next) =>
            Enabled(app.Configuration, name) ? await next(context) : Disabled());
        return group;
    }

    private static IResult Disabled() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        type: "urn:tokyows:feature-disabled",
        title: "This feature is disabled.");
}
