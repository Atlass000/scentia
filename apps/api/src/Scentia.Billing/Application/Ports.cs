using Scentia.Billing.Domain;

namespace Scentia.Billing.Application;

/// <summary>What a webhook event changes. Null fields mean "leave as is".</summary>
public sealed record SubscriptionUpdate(
    Guid? UserId, string? CustomerId, string? SubscriptionId, string? PlanCode, string? Status,
    DateTimeOffset? PeriodEnd, bool? CancelAtPeriodEnd);

public enum ApplyOutcome
{
    Applied,
    Duplicate,
    Stale,
    UnknownUser,
    Ignored,

    /// <summary>A second live subscription appeared for a user who already pays: the extra one must be cancelled at the provider.</summary>
    ExtraSubscription,
}

public enum CheckoutLock { Taken, AlreadySubscribed, InProgress }

public interface IBillingStore
{
    Task<Subscription?> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Records the event id and applies the update in one transaction. A second delivery of the same event is
    /// <see cref="ApplyOutcome.Duplicate"/>; an event older than the newest one applied is <see cref="ApplyOutcome.Stale"/>.
    /// </summary>
    Task<ApplyOutcome> ApplyEventAsync(string eventId, string type, DateTimeOffset created, SubscriptionUpdate? update, DateTimeOffset now, CancellationToken ct);

    Task DeleteUserAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Takes the per-user checkout lock in one transaction: refused when the user already pays, or when a checkout was
    /// opened less than <paramref name="window"/> ago. Two parallel requests can never both get <see cref="CheckoutLock.Taken"/>.
    /// </summary>
    Task<CheckoutLock> TryBeginCheckoutAsync(Guid userId, DateTimeOffset now, TimeSpan window, CancellationToken ct);

    /// <summary>Frees the checkout lock (Stripe could not create the page, or the user came back from it).</summary>
    Task ReleaseCheckoutAsync(Guid userId, CancellationToken ct);
}

/// <summary>The only place we talk to the payment provider. Tests replace it with a fake that never touches the network.</summary>
public interface IPaymentGateway
{
    Task<string> CreateCheckoutUrlAsync(Guid userId, string priceId, string? customerId, string successUrl, string cancelUrl, CancellationToken ct);

    Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct);

    Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct);
}

/// <summary>A verified, provider-neutral billing event. The provider's own parsing stays in its <see cref="IPaymentProvider"/>.</summary>
public sealed record PaymentEvent(string Id, string Type, DateTimeOffset Created, SubscriptionUpdate? Update);

/// <summary>What reading a webhook gave: a bad signature, or a verified event (null when it is not one we use).</summary>
public sealed record WebhookRead(bool SignatureValid, PaymentEvent? Event);

/// <summary>
/// One payment provider (Stripe today). Everything provider-specific lives behind this: how a webhook is signed and
/// parsed, and which header carries the signature. The rest of Billing only sees neutral events and updates.
/// </summary>
public interface IPaymentProvider
{
    string Name { get; }

    /// <summary>Name of the request header that carries the webhook signature.</summary>
    string SignatureHeader { get; }

    /// <summary>False when the webhook secret is not set: the endpoint answers 503.</summary>
    bool WebhookConfigured { get; }

    WebhookRead ReadWebhook(string payload, string? signature, DateTimeOffset now);
}

public sealed class PaymentException(string message, Exception? inner = null) : Exception(message, inner);
