using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace TokyoWS.Api;

internal static class LocalRequestGuard
{
    public const string TokenHeader = "X-TokyoWS-Operator-Token";

    public static void UseLocalRequestGuard(this WebApplication app)
    {
        var token = app.Configuration["Workspace:Operator:Token"];
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (!IsLoopbackHost(request.Host.Host))
            {
                await Results.Problem(statusCode: StatusCodes.Status421MisdirectedRequest, title: "TokyoWS only answers requests addressed to localhost.").ExecuteAsync(context);
                return;
            }

            if (Changes(request.Method) && request.Headers.Origin.FirstOrDefault() is { Length: > 0 } origin && !IsLoopbackOrigin(origin))
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Cross-site requests cannot change TokyoWS state.").ExecuteAsync(context);
                return;
            }

            if (Changes(request.Method) && request.Path.StartsWithSegments("/api") && !HasToken(request, token))
            {
                await Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "This change needs the operator token.").ExecuteAsync(context);
                return;
            }

            await next(context);
        });
    }

    internal static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    internal static bool IsLoopbackOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && IsLoopbackHost(uri.Host);

    internal static bool HasToken(HttpRequest request, string? expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
        {
            return true;
        }

        var supplied = request.Headers[TokenHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(supplied) && request.Headers.Authorization.FirstOrDefault() is { } authorization && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            supplied = authorization["Bearer ".Length..].Trim();
        }

        if (string.IsNullOrWhiteSpace(supplied))
        {
            return false;
        }

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        return expectedBytes.Length == suppliedBytes.Length && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }

    private static bool Changes(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));
}
