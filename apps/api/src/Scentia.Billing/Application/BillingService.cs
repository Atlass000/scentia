using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Billing.Domain;

namespace Scentia.Billing.Application;

public sealed record SubscriptionView(string Plan, string Status, DateTimeOffset? RenewsOrEndsAt, bool CancelAtPeriodEnd, bool CanManage);

public enum CheckoutOutcome { Started, Invalid, NotSold, AlreadySubscribed, Unavailable }

public sealed record CheckoutResult(CheckoutOutcome Outcome, string? Url = null);

public sealed class BillingService(
    IBillingStore store, IStripeGateway stripe, PlanCatalog plans, IOptions<BillingOptions> options,
    IConfiguration configuration, TimeProvider clock, ILogger<BillingService> log)
{
    public async Task<SubscriptionView> GetAsync(Guid userId, CancellationToken ct)
    {
        var s = await store.GetAsync(userId, ct);
        var paid = PlanRules.PaidPlan(s, clock.GetUtcNow());
        return new SubscriptionView(paid ?? "free", paid is null ? "none" : s!.Status, paid is null ? null : s!.CurrentPeriodEnd,
            paid is not null && s!.CancelAtPeriodEnd, s?.StripeCustomerId is not null);
    }

    public async Task<CheckoutResult> StartCheckoutAsync(Guid userId, string? plan, string? interval, CancellationToken ct)
    {
        if (!options.Value.CheckoutConfigured) return new CheckoutResult(CheckoutOutcome.Unavailable);
        if (plan is not ("essential" or "premium") || interval is not ("month" or "year")) return new CheckoutResult(CheckoutOutcome.Invalid);
        var price = plans.PriceFor(plan, interval);
        if (price is null) return new CheckoutResult(CheckoutOutcome.NotSold);

        var s = await store.GetAsync(userId, ct);
        if (PlanRules.PaidPlan(s, clock.GetUtcNow()) is not null) return new CheckoutResult(CheckoutOutcome.AlreadySubscribed);

        try
        {
            var url = await stripe.CreateCheckoutUrlAsync(userId, price, s?.StripeCustomerId, WebUrl("/account?checkout=success"), WebUrl("/account?checkout=cancelled"), ct);
            return new CheckoutResult(CheckoutOutcome.Started, url);
        }
        catch (StripeException e)
        {
            log.LogError(e, "Stripe checkout could not be created.");
            return new CheckoutResult(CheckoutOutcome.Unavailable);
        }
    }

    /// <summary>Null when the user has no Stripe customer yet or Stripe is unavailable.</summary>
    public async Task<string?> StartPortalAsync(Guid userId, CancellationToken ct)
    {
        var s = await store.GetAsync(userId, ct);
        if (s?.StripeCustomerId is not { } customer || !options.Value.CheckoutConfigured) return null;
        try
        {
            return await stripe.CreatePortalUrlAsync(customer, WebUrl("/account"), ct);
        }
        catch (StripeException e)
        {
            log.LogError(e, "Stripe portal could not be created.");
            return null;
        }
    }

    private string WebUrl(string path) => (configuration["Web:BaseUrl"] ?? string.Empty).TrimEnd('/') + path;
}

/// <summary>Billing's answer to "which paid plan does this user have right now": the better of the Stripe plan and any granted plan.</summary>
public sealed class PaidPlanSource(IBillingStore store, PlanCatalog plans, TimeProvider clock, IEnumerable<Scentia.Contracts.IPlanGrantSource> grants) : Scentia.Contracts.IPaidPlanSource
{
    private static int Rank(string? code) => code switch { "premium" => 2, "essential" => 1, _ => 0 };

    public async Task<Scentia.Contracts.PlanLimits?> GetAsync(Guid userId, CancellationToken ct)
    {
        var best = PlanRules.PaidPlan(await store.GetAsync(userId, ct), clock.GetUtcNow());
        foreach (var source in grants)
        {
            var granted = await source.GetGrantedPlanAsync(userId, ct);
            if (Rank(granted) > Rank(best)) best = granted;
        }

        return best is null ? null : plans.LimitsFor(best);
    }
}
