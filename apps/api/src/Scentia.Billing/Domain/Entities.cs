namespace Scentia.Billing.Domain;

/// <summary>What Stripe last told us about a user's subscription. Written only from verified webhooks.</summary>
public sealed class Subscription
{
    public Guid UserId { get; set; }

    /// <summary>"essential", "premium" or "none" (the price is not on our allow-list).</summary>
    public string PlanCode { get; set; } = "none";

    public string Status { get; set; } = "incomplete";
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }

    /// <summary>Creation time of the newest Stripe event applied; older events arriving late are ignored.</summary>
    public DateTimeOffset LastEventAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When a checkout was last opened. While it is recent no second checkout can be opened (one open payment page at a time).</summary>
    public DateTimeOffset? CheckoutStartedAt { get; set; }
}

/// <summary>An event id we have already processed (idempotency). Holds no personal data.</summary>
public sealed class StripeEvent
{
    public string EventId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; }
}

public static class PlanRules
{
    /// <summary>A webhook that renews the period may arrive a little late; this keeps a paying user from flickering to Free.</summary>
    public static readonly TimeSpan PeriodGrace = TimeSpan.FromDays(1);

    /// <summary>
    /// The paid plan code a subscription gives right now, or null for Free. Owner decision: only <c>active</c> and
    /// <c>trialing</c> count; <c>past_due</c> and everything else is Free at once.
    /// </summary>
    public static string? PaidPlan(Subscription? s, DateTimeOffset now)
    {
        if (s is null) return null;
        if (s.PlanCode is not ("essential" or "premium")) return null;
        if (s.Status is not ("active" or "trialing")) return null;
        if (s.CurrentPeriodEnd is { } end && end + PeriodGrace < now) return null;
        return s.PlanCode;
    }
}
