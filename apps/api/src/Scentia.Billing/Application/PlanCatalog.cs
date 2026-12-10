using Microsoft.Extensions.Options;
using Scentia.Contracts;

namespace Scentia.Billing.Application;

/// <summary>The paid plans we sell and the Stripe price ids we accept for them (an allow-list, never client input).</summary>
public sealed class PlanCatalog(IOptions<BillingOptions> options)
{
    private BillingOptions O => options.Value;

    /// <summary>The configured price for a plan and interval, or null when that combination is not sold.</summary>
    public string? PriceFor(string plan, string interval) => (plan, interval) switch
    {
        ("essential", "month") => Clean(O.Prices.Essential),
        ("premium", "month") => Clean(O.Prices.PremiumMonthly),
        ("premium", "year") => Clean(O.Prices.PremiumYearly),
        _ => null,
    };

    public string? PlanForPrice(string? priceId)
    {
        if (string.IsNullOrEmpty(priceId)) return null;
        if (priceId == Clean(O.Prices.Essential)) return "essential";
        if (priceId == Clean(O.Prices.PremiumMonthly) || priceId == Clean(O.Prices.PremiumYearly)) return "premium";
        return null;
    }

    public PlanLimits? LimitsFor(string planCode) => planCode switch
    {
        "essential" => new PlanLimits("essential", O.Essential.DailySearches, O.Essential.MonthlySearches, O.Essential.Favorites),
        "premium" => new PlanLimits("premium", O.Premium.DailySearches, O.Premium.MonthlySearches, O.Premium.Favorites),
        _ => null,
    };

    private static string? Clean(string? price) => !string.IsNullOrWhiteSpace(price) && price.StartsWith("price_", StringComparison.Ordinal) ? price : null;
}
