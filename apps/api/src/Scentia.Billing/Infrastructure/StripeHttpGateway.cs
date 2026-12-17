using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Scentia.Billing.Application;

namespace Scentia.Billing.Infrastructure;

/// <summary>Stripe's REST API over HttpClient (no SDK, so no extra dependency). Never logs request or response bodies.</summary>
public sealed partial class StripeHttpGateway(HttpClient http, IOptions<BillingOptions> options) : IPaymentGateway
{
    [GeneratedRegex("^sub_[A-Za-z0-9_]{1,64}$")]
    private static partial Regex SubscriptionId();

    [GeneratedRegex("^cus_[A-Za-z0-9_]{1,64}$")]
    private static partial Regex CustomerId();

    public async Task<string> CreateCheckoutUrlAsync(Guid userId, string priceId, string? customerId, string successUrl, string cancelUrl, CancellationToken ct)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "subscription"),
            new("line_items[0][price]", priceId),
            new("line_items[0][quantity]", "1"),
            new("client_reference_id", userId.ToString()),
            new("subscription_data[metadata][user_id]", userId.ToString()),
            new("success_url", successUrl),
            new("cancel_url", cancelUrl),
        };
        if (customerId is not null && CustomerId().IsMatch(customerId)) form.Add(new("customer", customerId));
        return await PostForUrlAsync("/v1/checkout/sessions", form, ct);
    }

    public Task<string> CreatePortalUrlAsync(string customerId, string returnUrl, CancellationToken ct)
    {
        if (!CustomerId().IsMatch(customerId)) throw new PaymentException("Invalid customer id.");
        return PostForUrlAsync("/v1/billing_portal/sessions", [new("customer", customerId), new("return_url", returnUrl)], ct);
    }

    public async Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct)
    {
        if (!SubscriptionId().IsMatch(subscriptionId)) throw new PaymentException("Invalid subscription id.");
        using var request = NewRequest(HttpMethod.Delete, $"/v1/subscriptions/{subscriptionId}");
        using var response = await SendAsync(request, ct);
        // 404 means it is already gone, which is what we want.
        if (!response.IsSuccessStatusCode && (int)response.StatusCode != 404) throw new PaymentException($"Stripe answered {(int)response.StatusCode}.");
    }

    private async Task<string> PostForUrlAsync(string path, List<KeyValuePair<string, string>> form, CancellationToken ct)
    {
        using var request = NewRequest(HttpMethod.Post, path);
        request.Content = new FormUrlEncodedContent(form);
        using var response = await SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new PaymentException($"Stripe answered {(int)response.StatusCode}.");
        try
        {
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var url = doc.RootElement.GetProperty("url").GetString();
            if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsStripeHttpsUrl(uri)) throw new PaymentException("Stripe sent no usable URL.");
            return url;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PaymentException("Stripe sent an unexpected answer.", e);
        }
    }

    /// <summary>The browser is sent to this address, so it must be https on a Stripe host (no open redirect, ASVS V5.1.5).</summary>
    public static bool IsStripeHttpsUrl(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && (uri.Host == "stripe.com" || uri.Host.EndsWith(".stripe.com", StringComparison.OrdinalIgnoreCase));

    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        var o = options.Value;
        var request = new HttpRequestMessage(method, new Uri(new Uri(o.ApiBase), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.SecretKey);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new PaymentException("Stripe could not be reached.", e);
        }
    }
}
