using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Scentia.Identity.Application;

namespace Scentia.Identity.Infrastructure;

/// <summary>
/// Cloudflare Turnstile server-side verification. Fixed host, https, no redirects, short timeout. The visitor's address
/// is not sent. Any failure (no token, bad token, outage) means "not verified": sign-up waits, nothing else is affected.
/// </summary>
public sealed class TurnstileHumanCheck(HttpClient http, IConfiguration configuration) : IHumanCheck
{
    public const string VerifyUrl = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    // Turnstile tokens are at most 2048 characters.
    private const int MaxTokenLength = 2048;

    public async Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken)
    {
        var secret = configuration["Security:HumanCheck:SecretKey"];
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength || string.IsNullOrWhiteSpace(secret))
        {
            return false;
        }

        try
        {
            using var response = await http.PostAsync(
                VerifyUrl,
                new FormUrlEncodedContent([new("secret", secret), new("response", token)]),
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return doc.RootElement.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException)
        {
            return false;
        }
    }
}
