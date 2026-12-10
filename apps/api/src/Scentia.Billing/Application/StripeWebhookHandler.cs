using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Scentia.Billing.Application;

/// <summary>Turns a verified Stripe event into a subscription update. Anything unexpected is acknowledged and ignored.</summary>
public sealed class StripeWebhookHandler(IBillingStore store, IStripeGateway stripe, PlanCatalog plans, TimeProvider clock, ILogger<StripeWebhookHandler> log)
{
    public async Task<ApplyOutcome> HandleAsync(string payload, CancellationToken ct)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            return ApplyOutcome.Ignored;
        }

        using (doc)
        {
            var root = doc.RootElement;
            var id = Str(root, "id");
            var type = Str(root, "type");
            if (root.ValueKind != JsonValueKind.Object || id is null || type is null || id.Length > 100 || type.Length > 100
                || !root.TryGetProperty("created", out var createdEl) || !createdEl.TryGetInt64(out var createdSeconds)
                || !root.TryGetProperty("data", out var data) || !data.TryGetProperty("object", out var obj) || obj.ValueKind != JsonValueKind.Object)
            {
                return ApplyOutcome.Ignored;
            }

            var created = DateTimeOffset.FromUnixTimeSeconds(createdSeconds);
            var update = type switch
            {
                "checkout.session.completed" => FromCheckout(obj),
                "customer.subscription.created" or "customer.subscription.updated" => FromSubscription(obj, deleted: false),
                "customer.subscription.deleted" => FromSubscription(obj, deleted: true),
                _ => null,
            };

            var outcome = await store.ApplyEventAsync(id, type, created, update, clock.GetUtcNow(), ct);
            if (outcome == ApplyOutcome.ExtraSubscription && update?.SubscriptionId is { } extra)
            {
                // The customer already pays through another subscription: end the extra one so they are not billed twice.
                try
                {
                    await stripe.CancelSubscriptionAsync(extra, ct);
                    log.LogError("A second subscription {Subscription} appeared for a paying customer and was cancelled. Check whether its first payment needs a refund.", extra);
                }
                catch (StripeException e)
                {
                    log.LogCritical(e, "A second subscription {Subscription} appeared for a paying customer and could NOT be cancelled. Cancel it in the Stripe dashboard.", extra);
                }
            }

            if (outcome == ApplyOutcome.UnknownUser) log.LogWarning("Stripe event {Type} for an unknown customer was ignored.", type);
            return outcome;
        }
    }

    private static SubscriptionUpdate? FromCheckout(JsonElement session)
    {
        if (Str(session, "mode") != "subscription") return null;
        if (!Guid.TryParse(Str(session, "client_reference_id"), out var userId)) return null;
        return new SubscriptionUpdate(userId, Str(session, "customer"), Str(session, "subscription"), null, null, null, null);
    }

    private SubscriptionUpdate? FromSubscription(JsonElement sub, bool deleted)
    {
        var customer = Str(sub, "customer");
        if (customer is null) return null;

        Guid? userId = null;
        if (sub.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object && Guid.TryParse(Str(meta, "user_id"), out var uid)) userId = uid;

        string? priceId = null;
        DateTimeOffset? periodEnd = Unix(sub, "current_period_end");
        if (sub.TryGetProperty("items", out var items) && items.TryGetProperty("data", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
        {
            var item = arr[0];
            if (item.TryGetProperty("price", out var price)) priceId = Str(price, "id");
            periodEnd ??= Unix(item, "current_period_end");
        }

        var status = deleted ? "canceled" : Str(sub, "status");
        var cancelAtEnd = sub.TryGetProperty("cancel_at_period_end", out var c) && c.ValueKind is JsonValueKind.True or JsonValueKind.False ? c.GetBoolean() : (bool?)null;
        return new SubscriptionUpdate(userId, customer, Str(sub, "id"), plans.PlanForPrice(priceId) ?? "none", status, periodEnd, cancelAtEnd);
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTimeOffset? Unix(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var s) ? DateTimeOffset.FromUnixTimeSeconds(s) : null;
}
