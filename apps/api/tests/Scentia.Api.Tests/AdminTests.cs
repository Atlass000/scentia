using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Admin.Infrastructure;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class AdminFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["RateLimit:AdminPerMinute"] = "100000",
    };
}

public static class AdminHelpers
{
    /// <summary>Gives exactly this user the admin role through the same startup path real deployments use.</summary>
    public static async Task<TestUser> MakeAdminAsync(ApiFixture api, TestUser user, params string[] alsoKeep)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUserAdmin>().ApplyAdminListAsync([user.Email, .. alsoKeep], CancellationToken.None);
        return user;
    }

    public static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    public static Task<HttpResponseMessage> Post(TestUser u, string url, object? body = null) => u.Client.PostAsJsonAsync(url, body ?? new { });
}

public sealed class AdminAccessTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    private IEnumerable<RouteEndpoint> AdminEndpoints() =>
        api.Factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/admin", StringComparison.Ordinal) == true);

    private static string Url(RouteEndpoint e) => e.RoutePattern.RawText!
        .Replace("{id:guid}", Guid.NewGuid().ToString()).Replace("{id}", "some-id");

    [Fact]
    public async Task Every_admin_endpoint_refuses_signed_out_visitors_and_ordinary_users()
    {
        var endpoints = AdminEndpoints().ToList();
        Assert.True(endpoints.Count >= 12);
        var user = await TestUsers.SignedInAsync(api);
        var anonymous = TestUsers.NewClient(api);

        foreach (var e in endpoints)
        {
            var method = new HttpMethod(e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single());
            HttpRequestMessage Request() => new(method, Url(e)) { Content = method == HttpMethod.Get ? null : JsonContent.Create(new { password = user.Password }) };

            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(Request())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.SendAsync(Request())).StatusCode);
        }
    }

    [Fact]
    public void Every_admin_endpoint_needs_the_admin_policy_a_rate_limit_and_is_never_anonymous()
    {
        foreach (var e in AdminEndpoints())
        {
            Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.Contains(e.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy == AdminModule.Policy);
            Assert.NotNull(e.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>());
        }
    }

    [Fact]
    public async Task Taking_the_role_away_ends_admin_access_on_the_very_next_request()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("/api/v1/admin/dashboard")).StatusCode);

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUserAdmin>().ApplyAdminListAsync([], CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
    }

    [Fact]
    public async Task The_configured_list_is_the_only_source_of_admins_and_only_confirmed_accounts_count()
    {
        var keep = await TestUsers.SignedInAsync(api);
        var drop = await TestUsers.SignedInAsync(api);
        await AdminHelpers.MakeAdminAsync(api, drop);
        var unconfirmed = TestUsers.NewClient(api);
        var unconfirmedEmail = $"pending-{Guid.NewGuid():N}@example.test";
        await unconfirmed.PostAsJsonAsync("/api/v1/auth/register", new { email = unconfirmedEmail, displayName = "Pending", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<IUserAdmin>();
            await admin.ApplyAdminListAsync([keep.Email.ToUpperInvariant(), unconfirmedEmail, "nobody@example.test"], CancellationToken.None);
            Assert.True(await admin.IsAdminAsync(keep.Id, CancellationToken.None)); // case does not matter
            Assert.False(await admin.IsAdminAsync(drop.Id, CancellationToken.None)); // not listed any more: revoked
            var found = await admin.SearchAsync(unconfirmedEmail, 1, 25, CancellationToken.None);
            Assert.False(found.Items.Single().IsAdmin); // listed but never confirmed: no
        }
    }

    [Fact]
    public async Task Admin_answers_are_never_cacheable_and_the_dashboard_reports_health()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));

        var response = await admin.Client.GetAsync("/api/v1/admin/dashboard");
        var json = await AdminHelpers.Json(response);

        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.True(json.GetProperty("healthy").GetBoolean());
        var modules = json.GetProperty("health").EnumerateArray().Select(m => m.GetProperty("module").GetString()).ToList();
        foreach (var m in new[] { "identity", "catalog", "library", "billing", "referrals", "admin" }) Assert.Contains(m, modules);
        Assert.All(json.GetProperty("health").EnumerateArray(), m => Assert.Equal(0, m.GetProperty("pendingMigrations").GetInt32()));
        Assert.True(json.GetProperty("users").GetProperty("total").GetInt32() >= 1);
    }

    [Fact]
    public void The_audit_trail_can_only_be_added_to_and_read()
    {
        var members = typeof(Scentia.Admin.Application.IAdminAudit).GetMethods().Select(m => m.Name).Order().ToList();
        Assert.Equal(["ListAsync", "WriteAsync"], members);
        var audit = AdminEndpoints().Where(e => e.RoutePattern.RawText!.EndsWith("/audit", StringComparison.Ordinal)).ToList();
        Assert.All(audit, e => Assert.Equal("GET", e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single()));
    }
}

public sealed class AdminCatalogTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    private async Task<(TestUser Admin, string Id)> Setup(string name = "Admin Scent")
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        return (admin, await TestUsers.SeedFragranceAsync(api, name, "Admin House"));
    }

    private static object Edit(string name = "Renamed", string house = "Admin House", int? year = 2020, string? gender = "unisex") =>
        new { name, house, year, concentration = "EDP", gender, category = "niche", family = "Woody", description = "A <b>note</b>." };

    [Fact]
    public async Task Hiding_removes_a_fragrance_from_visitors_and_unhiding_brings_it_back_both_audited()
    {
        var (admin, id) = await Setup();
        var visitor = api.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync($"/api/v1/fragrances/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/fragrances/{id}/hide")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/v1/fragrances/{id}")).StatusCode);
        var hidden = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances?status=hidden&query=Admin%20Scent"));
        Assert.Contains(hidden.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == id);

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/fragrances/{id}/unhide")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync($"/api/v1/fragrances/{id}")).StatusCode);

        var audit = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"));
        var actions = audit.GetProperty("items").EnumerateArray().Where(a => a.GetProperty("targetId").GetString() == id).Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("catalog.hide", actions);
        Assert.Contains("catalog.unhide", actions);
    }

    [Fact]
    public async Task A_valid_edit_changes_the_fields_keeps_the_id_and_records_old_and_new_values()
    {
        var (admin, id) = await Setup("Before Edit");

        var response = await admin.Client.PutAsJsonAsync($"/api/v1/admin/fragrances/{id}", Edit());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances/{id}"));
        Assert.Equal(id, detail.GetProperty("id").GetString());
        Assert.Equal("Renamed", detail.GetProperty("name").GetString());
        Assert.Equal(2020, detail.GetProperty("year").GetInt32());
        Assert.Equal("unisex", detail.GetProperty("gender").GetString());
        var visible = await AdminHelpers.Json(await api.Factory.CreateClient().GetAsync($"/api/v1/fragrances/{id}"));
        Assert.Equal("Renamed", visible.GetProperty("name").GetString());

        var audit = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"));
        var edit = audit.GetProperty("items").EnumerateArray().First(a => a.GetProperty("action").GetString() == "catalog.edit" && a.GetProperty("targetId").GetString() == id);
        Assert.Contains("Before Edit", edit.GetProperty("detail").GetString());
        Assert.Contains("Renamed", edit.GetProperty("detail").GetString());

        var again = await AdminHelpers.Json(await admin.Client.PutAsJsonAsync($"/api/v1/admin/fragrances/{id}", Edit())); // no change, no new audit row
        Assert.Empty(again.GetProperty("changed").EnumerateArray());
    }

    [Theory]
    [InlineData("", "House", 2020, "unisex")]
    [InlineData("Name", "", 2020, "unisex")]
    [InlineData("Name", "House", 1500, "unisex")]
    [InlineData("Name", "House", 3000, "unisex")]
    [InlineData("Name", "House", 2020, "7")]
    [InlineData("Name", "House", 2020, "robot")]
    [InlineData("Bad\u0000Name", "House", 2020, "unisex")]
    public async Task Invalid_edits_are_refused_with_reasons_and_change_nothing(string name, string house, int year, string gender)
    {
        var (admin, id) = await Setup("Stays Same");

        var response = await admin.Client.PutAsJsonAsync($"/api/v1/admin/fragrances/{id}", Edit(name, house, year, gender));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty((await AdminHelpers.Json(response)).GetProperty("errors").EnumerateArray());
        Assert.Equal("Stays Same", (await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances/{id}"))).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Too_long_values_and_unknown_or_malformed_ids_are_refused()
    {
        var (admin, id) = await Setup();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/fragrances/{id}", Edit(name: new string('a', 201)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/fragrances/{id}", new { name = "N", house = "H", description = new string('d', 4001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PutAsJsonAsync("/api/v1/admin/fragrances/does-not-exist--x", Edit())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PutAsJsonAsync("/api/v1/admin/fragrances/UPPER--CASE", Edit())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, "/api/v1/admin/fragrances/a%27%20OR%201%3D1--/hide")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.GetAsync("/api/v1/admin/fragrances/nope--nope")).StatusCode);
    }

    [Fact]
    public async Task Search_treats_wildcards_and_injection_as_plain_text_and_paging_is_capped()
    {
        var (admin, _) = await Setup("Plain Name");

        foreach (var q in new[] { "%", "_", "\\", "' OR 1=1 --", "'; DROP TABLE catalog.fragrances; --" })
        {
            var json = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances?query={Uri.EscapeDataString(q)}"));
            Assert.Equal(0, json.GetProperty("total").GetInt32());
        }

        var wild = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/fragrances?page=-5"));
        Assert.Equal(1, wild.GetProperty("page").GetInt32());
        var huge = await admin.Client.GetAsync("/api/v1/admin/fragrances?page=99999999999");
        Assert.True(huge.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest);
        Assert.True((await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/fragrances"))).GetProperty("items").GetArrayLength() <= 25);
        Assert.True((await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/fragrances?query=Plain"))).GetProperty("total").GetInt32() >= 1);
    }
}

public sealed class AdminUserTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    private async Task<TestUser> NewAdmin() => await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));

    private static async Task<HttpResponseMessage> TryLogin(ApiFixture api, TestUser u) =>
        await TestUsers.NewClient(api).PostAsJsonAsync("/api/v1/auth/login", new { email = u.Email, password = u.Password });

    [Fact]
    public async Task An_admin_finds_users_by_address_prefix_and_sees_no_secrets()
    {
        var admin = await NewAdmin();
        var target = await TestUsers.SignedInAsync(api);

        var found = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/users?query={target.Email[..14]}"));
        Assert.Contains(found.GetProperty("items").EnumerateArray(), u => u.GetProperty("email").GetString() == target.Email);

        var response = await admin.Client.GetAsync($"/api/v1/admin/users/{target.Id}");
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ipAddress", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(target.Password, text);
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal("free", json.GetProperty("plan").GetProperty("plan").GetString());

        var audit = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit")); // looking is recorded
        Assert.Contains(audit.GetProperty("items").EnumerateArray(), a => a.GetProperty("action").GetString() == "user.view" && a.GetProperty("targetId").GetString() == target.Id.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.GetAsync($"/api/v1/admin/users/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Locking_needs_the_password_ends_the_sessions_blocks_sign_in_and_unlocking_restores_it()
    {
        var admin = await NewAdmin();
        var target = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.OK, (await target.Client.GetAsync("/api/v1/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/lock", new { password = "wrong password" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/lock", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await target.Client.GetAsync("/api/v1/me")).StatusCode); // nothing changed

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/lock", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await target.Client.GetAsync("/api/v1/me")).StatusCode); // session ended
        Assert.NotEqual(HttpStatusCode.OK, (await TryLogin(api, target)).StatusCode);
        Assert.True((await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/users/{target.Id}"))).GetProperty("user").GetProperty("locked").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/unlock", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TryLogin(api, target)).StatusCode);

        var actions = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).GetProperty("items").EnumerateArray()
            .Where(a => a.GetProperty("targetId").GetString() == target.Id.ToString()).Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("user.lock", actions);
        Assert.Contains("user.unlock", actions);
    }

    [Fact]
    public async Task Sign_out_everywhere_ends_the_sessions_but_allows_signing_in_again()
    {
        var admin = await NewAdmin();
        var target = await TestUsers.SignedInAsync(api);

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/sign-out", new { password = admin.Password })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await target.Client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TryLogin(api, target)).StatusCode);
    }

    [Fact]
    public async Task Admins_cannot_lock_themselves_or_each_other_and_unknown_users_are_404()
    {
        var admin = await NewAdmin();
        var other = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api), admin.Email);

        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{admin.Id}/lock", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{other.Id}/lock", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{other.Id}/sign-out", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{Guid.NewGuid()}/lock", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.Client.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Guessing_the_admin_password_through_the_confirmation_box_locks_the_admin_out()
    {
        var admin = await NewAdmin();
        var target = await TestUsers.SignedInAsync(api);

        for (var i = 0; i < 6; i++) await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/lock", new { password = $"guess {i}" });

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{target.Id}/lock", new { password = admin.Password })).StatusCode); // even the right one, now
        Assert.NotEqual(HttpStatusCode.OK, (await TryLogin(api, admin)).StatusCode);
    }
}

public sealed class AdminFloodFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["RateLimit:AdminPerMinute"] = "5",
    };
}

public sealed class AdminFloodTests(AdminFloodFixture api) : IClassFixture<AdminFloodFixture>
{
    [Fact]
    public async Task Admin_endpoints_are_rate_limited()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) statuses.Add((await admin.Client.GetAsync("/api/v1/admin/dashboard")).StatusCode);

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }
}

public sealed class AdminTwoFactorResetTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    [Fact]
    public async Task An_admin_can_reset_a_users_two_step_sign_in_with_their_password_and_it_is_audited_and_mailed()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        var target = await TestUsers.SignedInAsync(api);
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Scentia.Identity.Domain.AppUser>>();
            var user = (await users.FindByIdAsync(target.Id.ToString()))!;
            user.TwoFactorEnabled = true;
            user.TotpSecret = "protected-secret";
            await users.UpdateAsync(user);
            await scope.ServiceProvider.GetRequiredService<Scentia.Identity.Application.IRecoveryCodeStore>().ReplaceAsync(user.Id, ["AAAA"], default);
        }

        var url = $"/api/v1/admin/users/{target.Id}/reset-two-factor";
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, url, new { password = "wrong password here" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, url, new { password = admin.Password })).StatusCode);

        await using var check = api.Factory.Services.CreateAsyncScope();
        var after = (await check.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Scentia.Identity.Domain.AppUser>>().FindByIdAsync(target.Id.ToString()))!;
        Assert.False(after.TwoFactorEnabled);
        Assert.Null(after.TotpSecret);
        Assert.Equal(0, await check.ServiceProvider.GetRequiredService<Scentia.Identity.Application.IRecoveryCodeStore>().CountUnusedAsync(target.Id, default));
        Assert.Equal(HttpStatusCode.Unauthorized, (await target.Client.GetAsync("/api/v1/me")).StatusCode); // sessions ended
        Assert.Contains(api.Mail.SentTo(target.Email), m => m.Subject.Contains("Two-step sign-in was reset"));
        var audit = await admin.Client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/admin/audit");
        Assert.Contains(audit.GetProperty("items").EnumerateArray(), a => a.GetProperty("action").GetString() == "user.reset_two_factor" && a.GetProperty("targetId").GetString() == target.Id.ToString());
    }

    [Fact]
    public async Task Resetting_needs_an_admin_and_never_works_on_admins_or_unknown_users()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        var ordinary = await TestUsers.SignedInAsync(api);

        Assert.Equal(HttpStatusCode.Forbidden, (await ordinary.Client.PostAsJsonAsync($"/api/v1/admin/users/{admin.Id}/reset-two-factor", new { password = TestUsers.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{admin.Id}/reset-two-factor", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, $"/api/v1/admin/users/{Guid.NewGuid()}/reset-two-factor", new { password = admin.Password })).StatusCode);
    }
}
