using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Scentia.Billing.Application;

/// <summary>Stripe: checks the <c>Stripe-Signature</c> header and turns Stripe's event JSON into a neutral <see cref="PaymentEvent"/>.</summary>
public sealed class StripePaymentProvider(IOptions<BillingOptions> options, PlanCatalog plans) : IPaymentProvider
{
    public string Name => "stripe";

    public string SignatureHeader => "Stripe-Signature";

    public bool WebhookConfigured => !string.IsNullOrEmpty(options.Value.WebhookSecret);

    public WebhookRead ReadWebhook(string payload, string? signature, DateTimeOffset now)
    {
        var o = options.Value;
        if (!WebhookSignature.Verify(payload, signature, o.WebhookSecret ?? string.Empty, now, TimeSpan.FromSeconds(o.WebhookToleranceSeconds)))
        {
            return new WebhookRead(false, null);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            return new WebhookRead(true, null);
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
                return new WebhookRead(true, null);
            }

            var update = type switch
            {
                "checkout.session.completed" => FromCheckout(obj),
                "customer.subscription.created" or "customer.subscription.updated" => FromSubscription(obj, deleted: false),
                "customer.subscription.deleted" => FromSubscription(obj, deleted: true),
                _ => null,
            };
            return new WebhookRead(true, new PaymentEvent(id, type, DateTimeOffset.FromUnixTimeSeconds(createdSeconds), update));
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
