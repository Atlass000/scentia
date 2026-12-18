using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Scentia.Api;
using Scentia.Billing.Api;
using Scentia.Billing.Infrastructure;
using Scentia.Catalog.Api;
using Scentia.Catalog.Infrastructure;
using Scentia.Identity.Api;
using Scentia.Identity.Infrastructure;
using Scentia.Admin.Api;
using Scentia.Admin.Infrastructure;
using Scentia.Community.Api;
using Scentia.Community.Infrastructure;
using Scentia.Referrals.Api;
using Scentia.Referrals.Infrastructure;
using Scentia.Library.Api;
using Scentia.Library.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddScentiaObservability();

// The API only takes small JSON bodies (ASVS V13/V4); anything bigger is refused before it is read.
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = RequestLimitsMiddleware.MaxBodyBytes;
});

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddCatalogModule();
builder.Services.AddLibraryModule();
builder.Services.AddBillingModule();
builder.Services.AddReferralsModule();
builder.Services.AddCommunityModule();
builder.Services.AddAdminModule();
builder.Services.AddHostedService<RetentionWorker>();

// Brute-force and abuse protection for the anonymous auth endpoints (ASVS V2/V6), per client address.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddPerAddressPolicy(options, AuthEndpoints.RateLimitPolicy, "RateLimit:AuthPerMinute", 10);
    AddPerAddressPolicy(options, CatalogEndpoints.PublicPolicy, "RateLimit:PublicPerMinute", 120);
    AddPerAddressPolicy(options, LibraryEndpoints.RateLimitPolicy, "RateLimit:MePerMinute", 120);
    // Stripe calls from a few addresses; generous, but a flood is still cut off.
    AddPerAddressPolicy(options, BillingEndpoints.WebhookPolicy, "RateLimit:WebhookPerMinute", 300);
    // Guessing invite codes is the only thing this endpoint can be used for, so it is limited hard.
    AddPerAddressPolicy(options, ReferralEndpoints.RedeemPolicy, "RateLimit:RedeemPerMinute", 5);
    AddPerAddressPolicy(options, AdminEndpoints.RateLimitPolicy, "RateLimit:AdminPerMinute", 60);
    // A search can make us ask an outside source, so it is limited harder than plain reads.
    AddPerAddressPolicy(options, CatalogEndpoints.SearchPolicy, "RateLimit:SearchPerMinute", 20);
});

var app = builder.Build();

ProductionSettingsCheck.EnsureSafe(app);
app.EnsureNoLiveStripeKeyUnlessAllowed();
app.EnsureTwoFactorRequiredInProduction();

await app.MigrateIdentityIfRequestedAsync();
await app.MigrateCatalogIfRequestedAsync();
await app.MigrateLibraryIfRequestedAsync();
await app.MigrateBillingIfRequestedAsync();
await app.MigrateReferralsIfRequestedAsync();
await app.MigrateCommunityIfRequestedAsync();
await app.MigrateAdminIfRequestedAsync();
await app.ApplyAdminListAsync();

// Deployment step: `Database:MigrateOnly=true` applies the migrations and exits (run with the owner's database user).
if (app.Configuration.GetValue<bool>("Database:MigrateOnly"))
{
    return;
}

// Real client address behind the reverse proxy; must run before anything that reads the address or scheme.
if (ForwardedHeadersSetup.Build(app.Configuration) is { } forwarded)
{
    app.UseForwardedHeaders(forwarded);
}

// Errors go to clients as RFC 9457 problem details, never as stack traces.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseMiddleware<RequestLogMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<RequestLimitsMiddleware>();
app.UseMiddleware<OriginCheckMiddleware>();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAuthEndpoints();
app.MapCatalogEndpoints();
app.MapLibraryEndpoints();
app.MapBillingEndpoints();
app.MapReferralEndpoints();
app.MapCommunityEndpoints();
app.MapAdminEndpoints();

app.Run();

static void AddPerAddressPolicy(RateLimiterOptions options, string name, string configKey, int defaultLimit) =>
    options.AddPolicy(name, context =>
    {
        // Read lazily so tests and deployments can change it through configuration.
        var limit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(configKey, defaultLimit);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });

// Makes the entry point visible to the integration tests.
public partial class Program;
