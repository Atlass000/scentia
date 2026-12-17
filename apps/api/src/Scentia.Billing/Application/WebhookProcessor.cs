using Microsoft.Extensions.Logging;

namespace Scentia.Billing.Application;

/// <summary>Applies a verified, provider-neutral event. Idempotency, ordering and the double-subscription guard live here.</summary>
public sealed class WebhookProcessor(IBillingStore store, IPaymentGateway gateway, TimeProvider clock, ILogger<WebhookProcessor> log)
{
    public async Task<ApplyOutcome> HandleAsync(PaymentEvent e, CancellationToken ct)
    {
        var outcome = await store.ApplyEventAsync(e.Id, e.Type, e.Created, e.Update, clock.GetUtcNow(), ct);
        if (outcome == ApplyOutcome.ExtraSubscription && e.Update?.SubscriptionId is { } extra)
        {
            // The customer already pays through another subscription: end the extra one so they are not billed twice.
            try
            {
                await gateway.CancelSubscriptionAsync(extra, ct);
                log.LogError("A second subscription {Subscription} appeared for a paying customer and was cancelled. Check whether its first payment needs a refund.", extra);
            }
            catch (PaymentException ex)
            {
                log.LogCritical(ex, "A second subscription {Subscription} appeared for a paying customer and could NOT be cancelled. Cancel it in the provider's dashboard.", extra);
            }
        }

        if (outcome == ApplyOutcome.UnknownUser) log.LogWarning("Billing event {Type} for an unknown customer was ignored.", e.Type);
        return outcome;
    }
}
