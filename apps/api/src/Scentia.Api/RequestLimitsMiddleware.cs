namespace Scentia.Api;

/// <summary>
/// Refuses oversized bodies up front using Content-Length (413). Kestrel enforces the same limit for chunked bodies;
/// this check also holds where Kestrel is not in front (tests, other hosts).
/// </summary>
public sealed class RequestLimitsMiddleware(RequestDelegate next)
{
    public const long MaxBodyBytes = 64 * 1024;

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.ContentLength is > MaxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
