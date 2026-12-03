namespace ArvindJobHunter.Api.Auth;

/// <summary>
/// Refuses what a web page on another site sends to this API.
/// <para>
/// A browser lets any page post to another site without asking that site first, as long as the request looks like
/// a form post. Such a page cannot read the answer, and the endpoints refuse what it can send. The request would
/// still be counted by the rate limiter, though, and enough of them would lock the owner out of signing in and of
/// resetting the password.
/// </para>
/// <para>
/// A browser names the page a request comes from in the Origin header whenever the request is not a plain GET. A
/// request that names another site is therefore refused before anything is counted. Scripts and tools send no
/// Origin header and are not affected.
/// </para>
/// </summary>
public static class OwnWebAppOnly
{
    private const int MaxOriginLength = 200;

    /// <param name="webBaseUrl">The address the web app is served from (Web:BaseUrl), the same one CORS allows.</param>
    public static IApplicationBuilder UseOwnWebAppOnly(this IApplicationBuilder app, string webBaseUrl)
    {
        var webApp = Uri.TryCreate(webBaseUrl, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : webBaseUrl.TrimEnd('/');
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("ArvindJobHunter.Api.OwnWebAppOnly");

        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            var origin = request.Headers.Origin.ToString();
            var changesNothing = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);
            if (changesNothing || origin.Length == 0 || IsOwn(origin, webApp, request))
            {
                await next(context);
                return;
            }

            logger.LogWarning("Refused {Method} {Path}: it comes from a page at {Origin}, and only the web app at {WebApp} may send requests",
                request.Method, request.Path, origin.Length > MaxOriginLength ? origin[..MaxOriginLength] + "…" : origin, webApp);
            await Results.Problem(
                $"This request comes from a web page on another site. The API accepts requests from its own web app at {webApp} only.",
                statusCode: StatusCodes.Status403Forbidden, title: "Request from another site").ExecuteAsync(context);
        });
    }

    /// <summary>The web app, or a page served by the API itself. "null", which a browser sends for a local file or a sandboxed frame, is neither.</summary>
    private static bool IsOwn(string origin, string webApp, HttpRequest request) =>
        string.Equals(origin, webApp, StringComparison.OrdinalIgnoreCase)
        || string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
}
