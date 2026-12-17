using Microsoft.Extensions.Logging;
using Scentia.Contracts;

namespace Scentia.Billing.Application;

/// <summary>Billing's part of "download my data" and "delete my account". Deleting also stops the Stripe subscription.</summary>
public sealed class BillingUserData(IBillingStore store, IPaymentGateway stripe, Microsoft.Extensions.Options.IOptions<BillingOptions> options, ILogger<BillingUserData> log)
    : IUserDataExporter, IUserDataEraser
{
    public string Name => "billing";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct)
    {
        var s = await store.GetAsync(userId, ct);
        return new
        {
            subscription = s is null ? null : new
            {
                plan = s.PlanCode, s.Status, s.CurrentPeriodEnd, s.CancelAtPeriodEnd, s.StripeCustomerId, s.StripeSubscriptionId,
            },
        };
    }

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        var s = await store.GetAsync(userId, ct);
        if (s?.StripeSubscriptionId is { } id && options.Value.CheckoutConfigured)
        {
            try
            {
                await stripe.CancelSubscriptionAsync(id, ct);
            }
            catch (PaymentException e)
            {
                // The account is deleted anyway; the owner sees this in the log and can cancel it in the Stripe dashboard.
                log.LogError(e, "Stripe subscription {SubscriptionId} could not be cancelled while deleting an account.", id);
            }
        }

        await store.DeleteUserAsync(userId, ct);
    }
}
