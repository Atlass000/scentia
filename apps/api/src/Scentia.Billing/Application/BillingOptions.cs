namespace Scentia.Billing.Application;

public sealed class BillingOptions
{
    /// <summary>Stripe secret key. Test keys only until the owner approves live payments.</summary>
    public string? SecretKey { get; set; }

    public string? WebhookSecret { get; set; }
    public string ApiBase { get; set; } = "https://api.stripe.com";
    public bool AllowLive { get; set; }
    public int WebhookToleranceSeconds { get; set; } = 300;

    public PriceIds Prices { get; set; } = new();

    public PlanLimitOptions Essential { get; set; } = new() { DailySearches = 10, MonthlySearches = 100, Favorites = int.MaxValue };
    public PlanLimitOptions Premium { get; set; } = new() { DailySearches = 100, MonthlySearches = int.MaxValue, Favorites = int.MaxValue };

    public bool CheckoutConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}

public sealed class PriceIds
{
    public string? Essential { get; set; }
    public string? PremiumMonthly { get; set; }
    public string? PremiumYearly { get; set; }
}

public sealed class PlanLimitOptions
{
    public int DailySearches { get; set; }
    public int MonthlySearches { get; set; }
    public int Favorites { get; set; }
}
