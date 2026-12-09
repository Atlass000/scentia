namespace Scentia.Api;

/// <summary>
/// CSRF defence in depth on top of SameSite=Strict (ASVS V3/V4): a state-changing request that carries an Origin header
/// must come from the web app's own origin. Requests without Origin (non-browser clients) carry no ambient cookie risk.
/// </summary>
public sealed class OriginCheckMiddleware(RequestDelegate next, IConfiguration configuration)
{
    private static readonly HashSet<string> Safe = ["GET", "HEAD", "OPTIONS"];

    public Task InvokeAsync(HttpContext context)
    {
        if (!Safe.Contains(context.Request.Method)
            && context.Request.Headers.Origin.ToString() is { Length: > 0 } origin
            && !string.Equals(origin, AllowedOrigin(), StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }

    private string AllowedOrigin() => (configuration["Web:BaseUrl"] ?? string.Empty).TrimEnd('/');
}
