using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;
using Scentia.Library.Application;

namespace Scentia.Api.Tests;

/// <summary>Visitors: 3 searches a month per browser (protected cookie) and a per-address daily backstop of 8.</summary>
public sealed class VisitorAllowanceFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Library:AnonymousMonthlySearches"] = "3",
        ["Library:AnonymousDailySearches"] = "8",
    };
}

// The tests share one address ("unknown" in the test server); together they use at most 7 of its 8 daily searches.
public sealed class VisitorAllowanceTests(VisitorAllowanceFixture api) : IClassFixture<VisitorAllowanceFixture>
{
    private const string Search = "/api/v1/fragrances/search?notes=oud";
    private static readonly int[] LeftAfterEachSearch = [2, 1, 0];

    private HttpClient Browser() =>
        api.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    // No cookie jar: the test sets the Cookie header itself and reads Set-Cookie as the browser would receive it.
    private HttpClient RawClient() =>
        api.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    private static string CurrentMonth() => DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static DateTimeOffset StartOfNextMonth()
    {
        var now = DateTime.UtcNow;
        return new DateTimeOffset(new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1));
    }

    private static string? VisitorCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(VisitorAllowanceCookie.Name + "=", StringComparison.Ordinal))
            : null;

    private string Token(string month, int used)
    {
        var tokens = api.Factory.Services.GetRequiredService<IVisitorAllowanceToken>();
        return tokens.Write(new VisitorAllowance(month, used));
    }

    private static HttpRequestMessage WithCookie(string value) =>
        new(HttpMethod.Get, Search) { Headers = { { "Cookie", $"{VisitorAllowanceCookie.Name}={value}" } } };

    [Fact]
    public async Task A_visitor_gets_three_searches_a_month_and_is_then_asked_to_create_an_account()
    {
        var browser = Browser();
        var left = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var ok = await browser.GetAsync(Search);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var quota = (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("quota");
            Assert.True(quota.GetProperty("anonymous").GetBoolean());
            left.Add(quota.GetProperty("remainingThisMonth").GetInt32());
        }

        var blocked = await browser.GetAsync(Search);

        Assert.Equal(LeftAfterEachSearch, left);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var problem = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("visitor_monthly", problem.GetProperty("reason").GetString());
        Assert.True(problem.GetProperty("anonymous").GetBoolean());
        Assert.Contains("account", problem.GetProperty("title").GetString());
        Assert.Equal(StartOfNextMonth(), problem.GetProperty("resetsAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task The_cookie_is_host_bound_http_only_secure_strict_and_expires_with_the_month()
    {
        var response = await RawClient().GetAsync(Search);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = VisitorCookie(response);
        Assert.NotNull(cookie);
        var lower = cookie.ToLowerInvariant();
        Assert.Contains("httponly", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("samesite=strict", lower);
        Assert.Contains("path=/", lower);
        Assert.Contains("expires=", lower);
        Assert.DoesNotContain("domain=", lower);
        Assert.DoesNotContain(CurrentMonth(), cookie); // the value is protected, not readable
    }

    [Fact]
    public async Task A_tampered_cookie_counts_as_a_new_browser_and_is_replaced()
    {
        var response = await RawClient().SendAsync(WithCookie("CfDJ8-not-a-real-token"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var quota = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("quota");
        Assert.Equal(2, quota.GetProperty("remainingThisMonth").GetInt32());
        Assert.NotNull(VisitorCookie(response));
    }

    [Fact]
    public async Task Last_months_count_does_not_carry_over()
    {
        var response = await RawClient().SendAsync(WithCookie(Token("2000-01", 3)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("quota").GetProperty("remainingThisMonth").GetInt32());
    }

    [Fact]
    public async Task A_used_up_month_is_refused_before_any_address_slot_is_spent()
    {
        var token = Token(CurrentMonth(), 3);

        // More refusals than the address allows in a day: none of them may touch the address counter.
        for (var i = 0; i < 8; i++)
        {
            var refused = await RawClient().SendAsync(WithCookie(token));
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.Equal("visitor_monthly", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
            Assert.Null(VisitorCookie(refused));
        }

        Assert.Equal(HttpStatusCode.OK, (await RawClient().GetAsync(Search)).StatusCode);
    }

    [Fact]
    public async Task Signed_in_users_never_get_the_visitor_cookie()
    {
        var user = await TestUsers.SignedInAsync(api);

        var response = await user.Client.GetAsync(Search);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(VisitorCookie(response));
        Assert.False((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("quota").GetProperty("anonymous").GetBoolean());
    }
}
