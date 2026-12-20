namespace Scentia.Api;

/// <summary>
/// Refuses oversized bodies up front using Content-Length (413). Kestrel enforces the same limit for chunked bodies;
/// this check also holds where Kestrel is not in front (tests, other hosts).
/// </summary>
public sealed class RequestLimitsMiddleware(RequestDelegate next)
{
    public const long MaxBodyBytes = 64 * 1024;

    /// <summary>The admin CSV import takes up to 1 MB; the route checks the admin policy and its own limit before it reads the body.</summary>
    public const long MaxImportBodyBytes = 1_200_000;

    private static bool IsCsvImport(HttpRequest request) =>
        HttpMethods.IsPost(request.Method) && request.Path.Equals("/api/v1/admin/catalog-staging/import", StringComparison.Ordinal) && request.ContentLength <= MaxImportBodyBytes;

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.ContentLength is > MaxBodyBytes && !IsCsvImport(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
