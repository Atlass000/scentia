using System.Threading.RateLimiting;
using Scentia.Api;
using Scentia.Identity.Api;
using Scentia.Identity.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// The API only takes small JSON bodies (ASVS V13/V4); anything bigger is refused before it is read.
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = RequestLimitsMiddleware.MaxBodyBytes;
});

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddIdentityModule();

// Brute-force and abuse protection for the anonymous auth endpoints (ASVS V2/V6), per client address.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimitPolicy, context =>
    {
        var limit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue("RateLimit:AuthPerMinute", 10);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
    });
});

var app = builder.Build();

await app.MigrateIdentityIfRequestedAsync();

// Errors go to clients as RFC 9457 problem details, never as stack traces.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<RequestLimitsMiddleware>();
app.UseMiddleware<OriginCheckMiddleware>();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAuthEndpoints();

app.Run();

// Makes the entry point visible to the integration tests.
public partial class Program;
