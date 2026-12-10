using Scentia.Billing.Domain;

namespace Scentia.Billing.Application;

/// <summary>What a webhook event changes. Null fields mean "leave as is".</summary>
public sealed record SubscriptionUpdate(
    Guid? UserId, string? CustomerId, string? SubscriptionId, string? PlanCode, string? Status,
    DateTimeOffset? PeriodEnd, bool? CancelAtPeriodEnd);

public enum ApplyOutcome { Applied, Duplicate, Stale, UnknownUser, Ignored }

public interface IBillingStore
{
    Task<Subscription?> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Records the event id and applies the update in one transaction. A second delivery of the same event is
    /// <see cref="ApplyOutcome.Duplicate"/>; an event older than the newest one applied is <see cref="ApplyOutcome.Stale"/>.
    /// </summary>
    Task<ApplyOutcome> ApplyEventAsync(string eventId, string type, DateTimeOffset created, SubscriptionUpdate? update, DateTimeOffset now, CancellationToken ct);

    Task DeleteUserAsync(Guid userId, CancellationToken ct);
}

/// <summary>The only place we talk to Stripe. Tests replace it with a fake that never touches the network.</summary>
public interface IStripeGateway
{
    Task<string> CreateCheckoutUrlAsync(Guid userId, string priceId, string? customerId, string successUrl, string cancelUrl, CancellationToken ct);

    Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct);

    Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct);
}

public sealed class StripeException(string message, Exception? inner = null) : Exception(message, inner);
