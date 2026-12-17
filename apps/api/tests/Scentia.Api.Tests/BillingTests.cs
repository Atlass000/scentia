using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Billing.Application;
using Scentia.Billing.Domain;
using Scentia.Billing.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class WebhookSignatureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Secret = "whsec_x";

    [Fact]
    public void A_correct_signature_is_accepted()
    {
        var header = WebhookSignature.Sign("{}", Secret, Now);
        Assert.True(WebhookSignature.Verify("{}", header, Secret, Now.AddSeconds(30), TimeSpan.FromMinutes(5)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("t=abc,v1=00")]
    [InlineData("v1=0000000000000000000000000000000000000000000000000000000000000000")]
    public void Missing_or_malformed_headers_are_refused(string? header)
    {
        Assert.False(WebhookSignature.Verify("{}", header, Secret, Now, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void A_wrong_secret_a_changed_body_and_an_old_timestamp_are_refused()
    {
        var header = WebhookSignature.Sign("{}", Secret, Now);
        Assert.False(WebhookSignature.Verify("{}", header, "whsec_other", Now, TimeSpan.FromMinutes(5)));
        Assert.False(WebhookSignature.Verify("{ }", header, Secret, Now, TimeSpan.FromMinutes(5)));
        Assert.False(WebhookSignature.Verify("{}", header, Secret, Now.AddMinutes(6), TimeSpan.FromMinutes(5)));
        Assert.False(WebhookSignature.Verify("{}", header, Secret, Now.AddMinutes(-6), TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void An_empty_secret_never_verifies()
    {
        var header = WebhookSignature.Sign("{}", "", Now);
        Assert.False(WebhookSignature.Verify("{}", header, "", Now, TimeSpan.FromMinutes(5)));
    }
}

public sealed class PlanRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static Subscription Sub(string status, string plan = "premium", DateTimeOffset? end = null) =>
        new() { UserId = Guid.NewGuid(), PlanCode = plan, Status = status, CurrentPeriodEnd = end ?? Now.AddDays(10) };

    [Theory]
    [InlineData("active", true)]
    [InlineData("trialing", true)]
    [InlineData("past_due", false)]
    [InlineData("unpaid", false)]
    [InlineData("canceled", false)]
    [InlineData("incomplete", false)]
    [InlineData("incomplete_expired", false)]
    [InlineData("paused", false)]
    public void Only_active_and_trialing_give_the_paid_plan(string status, bool paid)
    {
        Assert.Equal(paid, PlanRules.PaidPlan(Sub(status), Now) is not null);
    }

    [Fact]
    public void No_subscription_an_unknown_price_or_a_long_expired_period_mean_free()
    {
        Assert.Null(PlanRules.PaidPlan(null, Now));
        Assert.Null(PlanRules.PaidPlan(Sub("active", "none"), Now));
        Assert.Null(PlanRules.PaidPlan(Sub("active", end: Now.AddDays(-3)), Now));
        Assert.NotNull(PlanRules.PaidPlan(Sub("active", end: Now.AddHours(-2)), Now)); // renewal webhook a little late
    }
}

public sealed class BillingApiTests(BillingFixture api) : IClassFixture<BillingFixture>
{
    private static readonly string Customer = "cus_" + Guid.NewGuid().ToString("N")[..12];

    private static string Event(string id, string type, object obj, DateTimeOffset? created = null) =>
        JsonSerializer.Serialize(new { id, type, created = (created ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds(), data = new { @object = obj } });

    private static object Subscription(Guid userId, string customer, string status, string price = "price_premium_month", DateTimeOffset? end = null, bool cancelAtEnd = false) => new
    {
        id = "sub_" + customer[4..],
        customer,
        status,
        cancel_at_period_end = cancelAtEnd,
        metadata = new { user_id = userId },
        items = new { data = new[] { new { price = new { id = price }, current_period_end = (end ?? DateTimeOffset.UtcNow.AddDays(30)).ToUnixTimeSeconds() } } },
    };

    private async Task<HttpResponseMessage> PostWebhookAsync(string payload, string? signature = null, DateTimeOffset? signedAt = null)
    {
        var client = api.Factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/webhook") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Headers.Add("Stripe-Signature", signature ?? WebhookSignature.Sign(payload, BillingFixture.WebhookSecret, signedAt ?? DateTimeOffset.UtcNow));
        return await client.SendAsync(request);
    }

    private async Task SubscribeAsync(TestUser user, string customer, string status = "active", string price = "price_premium_month")
    {
        var completed = Event("evt_" + Guid.NewGuid().ToString("N"), "checkout.session.completed",
            new { mode = "subscription", client_reference_id = user.Id, customer, subscription = "sub_" + customer[4..] });
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(completed)).StatusCode);
        var created = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.created", Subscription(user.Id, customer, status, price));
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(created)).StatusCode);
    }

    private static async Task<JsonElement> PlanOf(TestUser user) =>
        (await user.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/subscription")).Clone();

    private async Task SaveFavoritesAsync(TestUser user, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var id = await TestUsers.SeedFragranceAsync(api, $"Fav {Guid.NewGuid():N}", "Billing House");
            var r = await user.Client.PutAsync($"/api/v1/me/favorites/{id}", null);
            Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        }
    }

    [Fact]
    public async Task Billing_endpoints_need_a_signed_in_user()
    {
        var anonymous = api.Factory.CreateClient();
        foreach (var (method, url) in new[] { (HttpMethod.Get, "/api/v1/me/subscription"), (HttpMethod.Post, "/api/v1/billing/checkout"), (HttpMethod.Post, "/api/v1/billing/portal") })
        {
            var response = await anonymous.SendAsync(new HttpRequestMessage(method, url) { Headers = { { "Origin", "https://app.test" } } });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_new_user_is_on_free_and_a_paid_subscription_lifts_the_limits_then_losing_it_brings_them_back()
    {
        var user = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());

        await SubscribeAsync(user, customer);
        var plan = await PlanOf(user);
        Assert.Equal("premium", plan.GetProperty("plan").GetString());
        Assert.Equal("active", plan.GetProperty("status").GetString());
        await SaveFavoritesAsync(user, 4); // Free would stop at 2

        var pastDue = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.updated", Subscription(user.Id, customer, "past_due"), DateTimeOffset.UtcNow.AddSeconds(5));
        await PostWebhookAsync(pastDue, signedAt: DateTimeOffset.UtcNow);
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString()); // owner decision: no grace
    }

    [Fact]
    public async Task A_cancelled_subscription_is_free_and_one_set_to_end_stays_paid_until_the_period_ends()
    {
        var user = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        await SubscribeAsync(user, customer, price: "price_essential");
        Assert.Equal("essential", (await PlanOf(user)).GetProperty("plan").GetString());

        var ending = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.updated", Subscription(user.Id, customer, "active", "price_essential", cancelAtEnd: true), DateTimeOffset.UtcNow.AddSeconds(2));
        await PostWebhookAsync(ending);
        var view = await PlanOf(user);
        Assert.Equal("essential", view.GetProperty("plan").GetString());
        Assert.True(view.GetProperty("cancelAtPeriodEnd").GetBoolean());

        var deleted = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.deleted", Subscription(user.Id, customer, "canceled", "price_essential"), DateTimeOffset.UtcNow.AddSeconds(4));
        await PostWebhookAsync(deleted);
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task A_price_that_is_not_on_our_list_gives_no_paid_plan()
    {
        var user = await TestUsers.SignedInAsync(api);
        await SubscribeAsync(user, "cus_" + Guid.NewGuid().ToString("N")[..12], price: "price_sneaky");

        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task The_same_event_twice_changes_nothing_and_an_older_event_cannot_undo_a_newer_one()
    {
        var user = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        await SubscribeAsync(user, customer);

        var newer = Event("evt_newer_" + Guid.NewGuid().ToString("N"), "customer.subscription.updated", Subscription(user.Id, customer, "canceled"), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(newer)).StatusCode);
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());

        var older = Event("evt_older_" + Guid.NewGuid().ToString("N"), "customer.subscription.updated", Subscription(user.Id, customer, "active"), DateTimeOffset.UtcNow.AddSeconds(10));
        await PostWebhookAsync(older);
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString()); // stale

        await PostWebhookAsync(newer); // replay of a processed event
        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());
        await using var scope = api.Factory.Services.CreateAsyncScope();
        Assert.Single(scope.ServiceProvider.GetRequiredService<BillingDb>().StripeEvents.Where(e => e.Type == "customer.subscription.updated" && e.EventId == JsonDocument.Parse(newer).RootElement.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task Unsigned_forged_tampered_and_replayed_webhooks_are_refused_and_change_nothing()
    {
        var user = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        var payload = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.created", Subscription(user.Id, customer, "active"));

        Assert.Equal(HttpStatusCode.BadRequest, (await PostWebhookAsync(payload, signature: "t=1,v1=" + new string('0', 64))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostWebhookAsync(payload, signature: WebhookSignature.Sign(payload, "whsec_attacker", DateTimeOffset.UtcNow))).StatusCode);
        var signedForOther = WebhookSignature.Sign(payload.Replace("premium", "x"), BillingFixture.WebhookSecret, DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostWebhookAsync(payload, signature: signedForOther)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostWebhookAsync(payload, signedAt: DateTimeOffset.UtcNow.AddHours(-1))).StatusCode); // replay window

        var noHeader = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/webhook") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Factory.CreateClient().SendAsync(noHeader)).StatusCode);

        Assert.Equal("free", (await PlanOf(user)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Garbage_and_oversized_bodies_do_no_harm()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync("not json")).StatusCode); // signed but meaningless: acknowledged, ignored
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync("{\"id\":1}")).StatusCode);
        var unknown = Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.updated", Subscription(Guid.NewGuid(), "cus_nobody", "active"));
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(unknown)).StatusCode); // unknown customer, no user hint known -> no row created? hint exists but row is created only through a checkout
        var big = new string('a', 70 * 1024);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await PostWebhookAsync(big)).StatusCode);
    }

    [Fact]
    public async Task Only_one_payment_page_can_be_open_at_a_time_even_when_requests_race()
    {
        var user = await TestUsers.SignedInAsync(api);
        var body = new { plan = "premium", interval = "month", acceptedRenewalTerms = true };

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)));

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, api.Stripe.Checkouts.Count(c => c.UserId == user.Id));
    }

    [Fact]
    public async Task Coming_back_from_the_payment_page_allows_a_new_attempt_at_once()
    {
        var user = await TestUsers.SignedInAsync(api);
        var body = new { plan = "essential", interval = "month", acceptedRenewalTerms = true };

        Assert.Equal(HttpStatusCode.OK, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PostAsync("/api/v1/billing/checkout/leave", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
    }

    [Fact]
    public async Task A_failed_checkout_does_not_leave_the_lock_behind()
    {
        var user = await TestUsers.SignedInAsync(api);
        var body = new { plan = "premium", interval = "month", acceptedRenewalTerms = true };
        api.Stripe.Fail = true;
        try
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
        }
        finally
        {
            api.Stripe.Fail = false;
        }

        Assert.Equal(HttpStatusCode.OK, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
    }

    [Fact]
    public async Task A_second_live_subscription_for_a_paying_user_is_cancelled_and_never_takes_over()
    {
        var user = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        await SubscribeAsync(user, customer, "active", "price_essential");
        Assert.Equal("essential", (await PlanOf(user)).GetProperty("plan").GetString());

        var extraId = "sub_extra" + Guid.NewGuid().ToString("N")[..8];
        var extra = new
        {
            id = extraId, customer, status = "active", cancel_at_period_end = false, metadata = new { user_id = user.Id },
            items = new { data = new[] { new { price = new { id = "price_premium_month" }, current_period_end = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds() } } },
        };
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(Event("evt_" + Guid.NewGuid().ToString("N"), "customer.subscription.created", extra))).StatusCode);

        Assert.Contains(extraId, api.Stripe.Cancelled);
        Assert.Equal("essential", (await PlanOf(user)).GetProperty("plan").GetString()); // the original plan is untouched
    }

    [Fact]
    public async Task Checkout_is_refused_unless_the_renewal_terms_were_accepted()
    {
        var user = await TestUsers.SignedInAsync(api);
        var before = api.Stripe.Checkouts.Count(c => c.UserId == user.Id);

        foreach (var body in new object[]
        {
            new { plan = "premium", interval = "month" },
            new { plan = "premium", interval = "month", acceptedRenewalTerms = false },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
        }

        Assert.Equal(before, api.Stripe.Checkouts.Count(c => c.UserId == user.Id));
    }

    [Fact]
    public async Task Checkout_maps_plan_and_interval_to_an_allow_listed_price_and_ignores_anything_else()
    {
        var user = await TestUsers.SignedInAsync(api);

        var ok = await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", new { plan = "premium", interval = "year", acceptedRenewalTerms = true });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("https://checkout.stripe.test/session", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString());
        var call = api.Stripe.Checkouts.Last(c => c.UserId == user.Id);
        Assert.Equal("price_premium_year", call.PriceId);
        Assert.Equal("https://app.test/account?checkout=success", call.SuccessUrl);
        Assert.Equal("https://app.test/account?checkout=cancelled", call.CancelUrl);

        foreach (var body in new object[]
        {
            new { plan = "premium", interval = "week", acceptedRenewalTerms = true }, new { plan = "gold", interval = "month", acceptedRenewalTerms = true },
            new { plan = "free", interval = "month", acceptedRenewalTerms = true }, new { plan = "essential", interval = "year", acceptedRenewalTerms = true },
            new { plan = "premium", acceptedRenewalTerms = true }, new { price = "price_premium_month", acceptedRenewalTerms = true },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", body)).StatusCode);
        }
    }

    [Fact]
    public async Task A_paying_user_cannot_start_a_second_checkout_and_can_open_the_portal()
    {
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.Conflict, (await user.Client.PostAsync("/api/v1/billing/portal", null)).StatusCode); // no billing account yet

        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        await SubscribeAsync(user, customer);

        Assert.Equal(HttpStatusCode.Conflict, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", new { plan = "essential", interval = "month", acceptedRenewalTerms = true })).StatusCode);
        var portal = await user.Client.PostAsync("/api/v1/billing/portal", null);
        Assert.Equal(HttpStatusCode.OK, portal.StatusCode);
        Assert.Contains(customer, api.Stripe.Portals);
    }

    [Fact]
    public async Task One_user_can_never_reach_another_users_subscription()
    {
        var alice = await TestUsers.SignedInAsync(api);
        var bob = await TestUsers.SignedInAsync(api);
        await SubscribeAsync(alice, "cus_" + Guid.NewGuid().ToString("N")[..12]);

        Assert.Equal("premium", (await PlanOf(alice)).GetProperty("plan").GetString());
        Assert.Equal("free", (await PlanOf(bob)).GetProperty("plan").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await bob.Client.PostAsync("/api/v1/billing/portal", null)).StatusCode);
    }

    [Fact]
    public async Task Stripe_being_down_gives_a_clean_503()
    {
        var user = await TestUsers.SignedInAsync(api);
        api.Stripe.Fail = true;
        try
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", new { plan = "premium", interval = "month", acceptedRenewalTerms = true })).StatusCode);
        }
        finally
        {
            api.Stripe.Fail = false;
        }
    }

    [Fact]
    public async Task Export_includes_the_subscription_and_deleting_the_account_cancels_it_at_Stripe_and_removes_the_rows()
    {
        var user = await TestUsers.SignedInAsync(api);
        var other = await TestUsers.SignedInAsync(api);
        var customer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        var otherCustomer = "cus_" + Guid.NewGuid().ToString("N")[..12];
        await SubscribeAsync(user, customer);
        await SubscribeAsync(other, otherCustomer);

        var export = JsonDocument.Parse(await (await user.Client.GetAsync("/api/v1/me/export")).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("premium", export.GetProperty("billing").GetProperty("subscription").GetProperty("plan").GetString());

        var delete = await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = user.Password }) });
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        Assert.Contains("sub_" + customer[4..], api.Stripe.Cancelled);
        Assert.DoesNotContain("sub_" + otherCustomer[4..], api.Stripe.Cancelled);
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDb>();
        Assert.Empty(db.Subscriptions.Where(s => s.UserId == user.Id));
        Assert.Single(db.Subscriptions.Where(s => s.UserId == other.Id));
    }
}

public sealed class WebhookFloodFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Billing:WebhookSecret"] = "whsec_flood",
        ["RateLimit:WebhookPerMinute"] = "5",
    };
}

public sealed class WebhookFloodTests(WebhookFloodFixture api) : IClassFixture<WebhookFloodFixture>
{
    [Fact]
    public async Task Webhook_flood_is_cut_off_by_the_rate_limit()
    {
        var client = api.Factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/webhook") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            request.Headers.Add("Stripe-Signature", "t=1,v1=" + new string('0', 64));
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        Assert.Equal(5, statuses.Count(s => s == HttpStatusCode.BadRequest));
        Assert.Equal(7, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }
}

public sealed class BillingSafetyTests
{
    private static WebApplicationFactory<Program> Factory(Dictionary<string, string?> extra) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=never_used",
            }).AddInMemoryCollection(extra));
        });

    [Fact]
    public void The_api_refuses_to_start_with_a_live_Stripe_key_unless_live_payments_are_allowed()
    {
        using var live = Factory(new() { ["Billing:SecretKey"] = "sk_live_abc" });
        Assert.Throws<InvalidOperationException>(() => live.CreateClient());

        using var restricted = Factory(new() { ["Billing:SecretKey"] = "rk_live_abc" });
        Assert.Throws<InvalidOperationException>(() => restricted.CreateClient());
    }

    [Fact]
    public void The_api_refuses_to_start_with_an_unknown_payment_provider()
    {
        using var unknown = Factory(new() { ["Billing:Provider"] = "paypal" });
        Assert.Throws<InvalidOperationException>(() => unknown.CreateClient());
    }

    [Fact]
    public async Task Without_a_webhook_secret_the_webhook_is_closed_and_without_a_key_checkout_is_unavailable()
    {
        await using var fixture = new NoBillingFixture();
        await fixture.InitializeAsync();
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/webhook") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            request.Headers.Add("Stripe-Signature", WebhookSignature.Sign("{}", "", DateTimeOffset.UtcNow));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await fixture.Factory.CreateClient().SendAsync(request)).StatusCode);

            var user = await TestUsers.SignedInAsync(fixture);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await user.Client.PostAsJsonAsync("/api/v1/billing/checkout", new { plan = "premium", interval = "month", acceptedRenewalTerms = true })).StatusCode);
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private sealed class NoBillingFixture : ApiFixture, IAsyncDisposable
    {
        async ValueTask IAsyncDisposable.DisposeAsync() => await DisposeAsync();
    }
}
