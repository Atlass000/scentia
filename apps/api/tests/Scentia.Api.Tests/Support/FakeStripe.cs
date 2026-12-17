using Microsoft.Extensions.DependencyInjection;
using Scentia.Billing.Application;

namespace Scentia.Api.Tests.Support;

/// <summary>Stands in for Stripe: records what we asked it to do and never touches the network.</summary>
public sealed class FakeStripe : IPaymentGateway
{
    public List<(Guid UserId, string PriceId, string? CustomerId, string SuccessUrl, string CancelUrl)> Checkouts { get; } = [];
    public List<string> Portals { get; } = [];
    public List<string> Cancelled { get; } = [];
    public bool Fail { get; set; }

    public Task<string> CreateCheckoutUrlAsync(Guid userId, string priceId, string? customerId, string successUrl, string cancelUrl, CancellationToken ct)
    {
        if (Fail) throw new PaymentException("down");
        Checkouts.Add((userId, priceId, customerId, successUrl, cancelUrl));
        return Task.FromResult("https://checkout.stripe.test/session");
    }

    public Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct)
    {
        Portals.Add(customerId);
        return Task.FromResult("https://billing.stripe.test/portal");
    }

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct)
    {
        Cancelled.Add(subscriptionId);
        return Task.CompletedTask;
    }
}

/// <summary>The API with test-mode Stripe settings and the fake gateway. Free users may save 2 favorites.</summary>
public sealed class BillingFixture : ApiFixture
{
    public const string WebhookSecret = "whsec_test_secret";
    public FakeStripe Stripe { get; } = new();

    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Billing:SecretKey"] = "sk_test_fake",
        ["Billing:WebhookSecret"] = WebhookSecret,
        ["Billing:Prices:Essential"] = "price_essential",
        ["Billing:Prices:PremiumMonthly"] = "price_premium_month",
        ["Billing:Prices:PremiumYearly"] = "price_premium_year",
        ["Library:FreeFavorites"] = "2",
    };

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<IPaymentGateway>(Stripe);
    }
}
