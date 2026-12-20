using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NetArchTest.Rules;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Domain;

namespace Scentia.Api.Tests;

/// <summary>
/// Executable architecture rules (ADR-014, ADR-020, ASVS V8): the layering of the Identity module and the
/// deny-by-default policy cannot be broken by accident, because CI fails.
/// </summary>
public sealed class ArchitectureTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static readonly System.Reflection.Assembly Identity = typeof(AppUser).Assembly;

    private static void AssertNoDependency(string from, params string[] forbidden)
    {
        var result = Types.InAssembly(Identity)
            .That().ResideInNamespace(from)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Domain_depends_on_nothing_else_in_the_module_and_not_on_the_database()
    {
        AssertNoDependency("Scentia.Identity.Domain",
            "Scentia.Identity.Application", "Scentia.Identity.Infrastructure", "Scentia.Identity.Api",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Http", "Npgsql");
    }

    [Fact]
    public void Application_does_not_know_infrastructure_api_or_the_database()
    {
        AssertNoDependency("Scentia.Identity.Application",
            "Scentia.Identity.Infrastructure", "Scentia.Identity.Api", "Microsoft.EntityFrameworkCore", "Npgsql", "MailKit");
    }

    [Fact]
    public void Infrastructure_does_not_know_the_http_endpoints()
    {
        AssertNoDependency("Scentia.Identity.Infrastructure", "Scentia.Identity.Api");
    }

    [Fact]
    public void Identity_module_does_not_reference_the_host_project()
    {
        var references = Identity.GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain("Scentia.Api", references);
    }

    // The only endpoints a signed-out visitor may call. Adding to this list is a conscious, reviewed decision.
    private static readonly HashSet<string> AnonymousAllowList =
    [
        "ANY /health",
        "POST /api/v1/auth/register",
        "POST /api/v1/auth/confirm-email",
        "POST /api/v1/auth/login",
        "POST /api/v1/auth/forgot-password",
        "POST /api/v1/auth/reset-password",
        "GET /api/v1/notes",
        "GET /api/v1/fragrances/search",
        "GET /api/v1/fragrances/ids",
        "GET /api/v1/fragrances/{id}",
        "GET /api/v1/fragrances/{id}/community",
        "GET /api/v1/fragrances/{id}/reviews",
        "GET /api/v1/fragrances/{id}/similar",
        "GET /api/v1/collections/{id:guid}",
        "GET /api/v1/fragrances/{id}/offers",
        "GET /api/v1/fragrances/{id}/photo",
        "GET /api/v1/rankings",
        // F3: public catalog browsing over our own database (no outside source, no quota).
        "GET /api/v1/catalog/search",
        "GET /api/v1/catalog/ask",
        "GET /api/v1/auth/pilot",
        "GET /api/v1/catalog/brands",
        "GET /api/v1/catalog/sitemap",
        "GET /api/v1/catalog/brands/{slug}",
        // Called by Stripe; authenticity comes from the signed payload (see BillingApiTests).
        "POST /api/v1/billing/webhook",
        // One-click unsubscribe from a mail (RFC 8058); authenticity comes from the signed token.
        "POST /api/v1/marketing/unsubscribe",
    ];

    [Fact]
    public void Only_the_allow_listed_endpoints_are_anonymous()
    {
        var anonymous = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe)
            .ToHashSet();

        Assert.Equal(AnonymousAllowList.OrderBy(x => x), anonymous.OrderBy(x => x));
    }

    [Fact]
    public void Every_anonymous_api_endpoint_is_rate_limited()
    {
        var unprotected = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>() is null)
            .Select(Describe)
            .ToList();

        Assert.Empty(unprotected);
    }

    private static readonly System.Reflection.Assembly Catalog = typeof(Scentia.Catalog.Domain.Fragrance).Assembly;

    private static void AssertCatalogNoDependency(string from, params string[] forbidden)
    {
        var result = Types.InAssembly(Catalog)
            .That().ResideInNamespace(from)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Catalog_domain_depends_on_nothing_else_in_the_module_and_not_on_the_database()
    {
        AssertCatalogNoDependency("Scentia.Catalog.Domain",
            "Scentia.Catalog.Application", "Scentia.Catalog.Infrastructure", "Scentia.Catalog.Api",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Http", "Npgsql");
    }

    [Fact]
    public void Catalog_application_does_not_know_infrastructure_api_the_database_or_http_clients()
    {
        AssertCatalogNoDependency("Scentia.Catalog.Application",
            "Scentia.Catalog.Infrastructure", "Scentia.Catalog.Api", "Microsoft.EntityFrameworkCore", "Npgsql", "System.Net.Http");
    }

    [Fact]
    public void Catalog_infrastructure_does_not_know_the_http_endpoints()
    {
        AssertCatalogNoDependency("Scentia.Catalog.Infrastructure", "Scentia.Catalog.Api");
    }

    [Fact]
    public void Modules_do_not_reference_each_other_or_the_host()
    {
        Assert.DoesNotContain("Scentia.Identity", Catalog.GetReferencedAssemblies().Select(a => a.Name));
        Assert.DoesNotContain("Scentia.Api", Catalog.GetReferencedAssemblies().Select(a => a.Name));
        Assert.DoesNotContain("Scentia.Catalog", Identity.GetReferencedAssemblies().Select(a => a.Name));
    }

    private static readonly System.Reflection.Assembly Library = typeof(Scentia.Library.Domain.Favorite).Assembly;

    [Fact]
    public void Library_layers_are_kept()
    {
        void Check(string from, params string[] forbidden)
        {
            var result = Types.InAssembly(Library).That().ResideInNamespace(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }

        Check("Scentia.Library.Domain", "Scentia.Library.Application", "Scentia.Library.Infrastructure", "Scentia.Library.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Library.Application", "Scentia.Library.Infrastructure", "Scentia.Library.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Library.Infrastructure", "Scentia.Library.Api");
    }

    private static readonly System.Reflection.Assembly Billing = typeof(Scentia.Billing.Domain.Subscription).Assembly;
    private static readonly System.Reflection.Assembly Referrals = typeof(Scentia.Referrals.Domain.ReferralCode).Assembly;
    private static readonly System.Reflection.Assembly Community = typeof(Scentia.Community.Domain.Rating).Assembly;
    private static readonly System.Reflection.Assembly Admin = typeof(Scentia.Admin.Domain.AdminAction).Assembly;

    [Fact]
    public void Billing_layers_are_kept()
    {
        void Check(string from, params string[] forbidden)
        {
            var result = Types.InAssembly(Billing).That().ResideInNamespace(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }

        Check("Scentia.Billing.Domain", "Scentia.Billing.Application", "Scentia.Billing.Infrastructure", "Scentia.Billing.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Billing.Application", "Scentia.Billing.Infrastructure", "Scentia.Billing.Api", "Microsoft.EntityFrameworkCore", "Npgsql", "System.Net.Http");
        Check("Scentia.Billing.Infrastructure", "Scentia.Billing.Api");
    }

    [Fact]
    public void Referrals_layers_are_kept()
    {
        void Check(string from, params string[] forbidden)
        {
            var result = Types.InAssembly(Referrals).That().ResideInNamespace(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }

        Check("Scentia.Referrals.Domain", "Scentia.Referrals.Application", "Scentia.Referrals.Infrastructure", "Scentia.Referrals.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Referrals.Application", "Scentia.Referrals.Infrastructure", "Scentia.Referrals.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Referrals.Infrastructure", "Scentia.Referrals.Api");
    }

    [Fact]
    public void Community_layers_are_kept()
    {
        void Check(string from, params string[] forbidden)
        {
            var result = Types.InAssembly(Community).That().ResideInNamespace(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }

        Check("Scentia.Community.Domain", "Scentia.Community.Application", "Scentia.Community.Infrastructure", "Scentia.Community.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Community.Application", "Scentia.Community.Infrastructure", "Scentia.Community.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Community.Infrastructure", "Scentia.Community.Api");
    }

    [Fact]
    public void Admin_layers_are_kept()
    {
        void Check(string from, params string[] forbidden)
        {
            var result = Types.InAssembly(Admin).That().ResideInNamespace(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{from} must not depend on {string.Join(", ", forbidden)}. Offenders: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }

        Check("Scentia.Admin.Domain", "Scentia.Admin.Application", "Scentia.Admin.Infrastructure", "Scentia.Admin.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Admin.Application", "Scentia.Admin.Infrastructure", "Scentia.Admin.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Check("Scentia.Admin.Infrastructure", "Scentia.Admin.Api");
    }

    [Fact]
    public void Modules_only_share_the_contracts_project()
    {
        string?[] Refs(System.Reflection.Assembly a) => a.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        foreach (var (module, others) in new[]
        {
            (Library, new[] { "Scentia.Identity", "Scentia.Catalog", "Scentia.Billing", "Scentia.Referrals", "Scentia.Community", "Scentia.Admin", "Scentia.Api" }),
            (Billing, new[] { "Scentia.Identity", "Scentia.Catalog", "Scentia.Library", "Scentia.Referrals", "Scentia.Admin", "Scentia.Api" }),
            (Referrals, new[] { "Scentia.Identity", "Scentia.Catalog", "Scentia.Library", "Scentia.Billing", "Scentia.Admin", "Scentia.Api" }),
            (Community, new[] { "Scentia.Identity", "Scentia.Catalog", "Scentia.Library", "Scentia.Billing", "Scentia.Referrals", "Scentia.Admin", "Scentia.Api" }),
            (Admin, new[] { "Scentia.Identity", "Scentia.Catalog", "Scentia.Library", "Scentia.Billing", "Scentia.Referrals", "Scentia.Admin", "Scentia.Api" }),
            (Catalog, new[] { "Scentia.Identity", "Scentia.Library", "Scentia.Billing", "Scentia.Referrals", "Scentia.Admin", "Scentia.Api" }),
            (Identity, new[] { "Scentia.Catalog", "Scentia.Library", "Scentia.Billing", "Scentia.Referrals", "Scentia.Admin", "Scentia.Api" }),
        })
        {
            Assert.All(others, other => Assert.DoesNotContain(other, Refs(module)));
        }
    }

    // Privacy by construction: a module that stores rows per user must be able to erase and export them.
    [Fact]
    public void Every_module_that_stores_per_user_data_can_erase_and_export_it()
    {
        foreach (var assembly in new[] { Library, Catalog, Billing, Referrals })
        {
            var storesUserData = assembly.GetTypes().Any(t => t.Namespace?.EndsWith(".Domain", StringComparison.Ordinal) == true
                && t.GetProperty("UserId") is not null);
            if (!storesUserData) continue;
            Assert.Contains(assembly.GetTypes(), t => typeof(Scentia.Contracts.IUserDataEraser).IsAssignableFrom(t) && !t.IsInterface);
            Assert.Contains(assembly.GetTypes(), t => typeof(Scentia.Contracts.IUserDataExporter).IsAssignableFrom(t) && !t.IsInterface);
        }
    }

    [Fact]
    public void Every_user_scoped_endpoint_is_signed_in_only_and_rate_limited()
    {
        var me = Endpoints().Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/me", StringComparison.Ordinal) == true).ToList();

        Assert.NotEmpty(me);
        Assert.All(me, e => Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>()));
        Assert.All(me, e => Assert.NotNull(e.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()));
    }

    [Fact]
    public async Task Fallback_policy_requires_a_signed_in_user()
    {
        var policies = api.Factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        var fallback = await policies.GetFallbackPolicyAsync();

        Assert.NotNull(fallback);
        Assert.Contains(fallback!.Requirements, r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    private IEnumerable<RouteEndpoint> Endpoints() =>
        api.Factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(s => s.Endpoints)
            .OfType<RouteEndpoint>();

    private static string Describe(RouteEndpoint e) =>
        $"{e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Single() ?? "ANY"} {e.RoutePattern.RawText}";
}
