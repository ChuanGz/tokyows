namespace TokyoWS.Api;

internal sealed record FeatureGate(IReadOnlyList<string> Names);

internal static class WorkbenchFeatures
{
    public static bool Enabled(IConfiguration configuration, string feature) =>
        bool.TryParse(configuration["Features:" + feature], out var enabled) && enabled;

    public static RouteGroupBuilder Feature(this WebApplication app, string route, params string[] names) =>
        app.MapGroup(route).WithMetadata(new FeatureGate(names));

    public static void UseFeatureGates(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            var gate = context.GetEndpoint()?.Metadata.GetMetadata<FeatureGate>();
            if (gate is null || gate.Names.Any(name => Enabled(app.Configuration, name)))
            {
                await next(context);
                return;
            }

            await Disabled().ExecuteAsync(context);
        });

    private static IResult Disabled() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        type: "urn:tokyows:feature-disabled",
        title: "This feature is disabled.");
}
