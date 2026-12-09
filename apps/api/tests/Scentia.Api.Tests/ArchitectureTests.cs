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
    public void Every_anonymous_state_changing_endpoint_is_rate_limited()
    {
        var unprotected = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Any(m => m != "GET") == true)
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>() is null)
            .Select(Describe)
            .ToList();

        Assert.Empty(unprotected);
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
