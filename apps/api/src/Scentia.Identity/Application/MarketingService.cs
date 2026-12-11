using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

/// <summary>
/// Marketing e-mail consent. Opt-in is a separate, unticked choice (never bundled with the terms). Every marketing
/// message must be built with <see cref="BuildMail"/>, which adds the unsubscribe link and the one-click
/// <c>List-Unsubscribe</c> headers (RFC 8058). The link carries a signed token that never expires, so an old
/// mail can still be used to leave. Transactional mail (confirm, reset, receipts) does not go through here.
/// </summary>
public sealed class MarketingService(
    UserManager<AppUser> users, IDataProtectionProvider protection, IOptions<WebOptions> web, IAuditLog audit, TimeProvider clock)
{
    private const string Purpose = "Scentia.Marketing.Unsubscribe.v1";

    private IDataProtector Protector => protection.CreateProtector(Purpose);

    public async Task<bool?> GetAsync(Guid userId)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : user.MarketingConsentAt is not null;
    }

    /// <summary>Returns false when the account no longer exists.</summary>
    public async Task<bool> SetAsync(Guid userId, bool optIn, ClientInfo client, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        if ((user.MarketingConsentAt is not null) == optIn)
        {
            return true;
        }

        user.MarketingConsentAt = optIn ? clock.GetUtcNow() : null;
        await users.UpdateAsync(user);
        await audit.WriteAsync(optIn ? AuditTypes.MarketingOptedIn : AuditTypes.MarketingOptedOut, user.Id, client, null, ct);
        return true;
    }

    /// <summary>Unsubscribes using the signed token from a mail. Same answer for repeat use; false only for a bad token.</summary>
    public async Task<bool> UnsubscribeAsync(string token, ClientInfo client, CancellationToken ct)
    {
        if (!TryReadToken(token, out var userId))
        {
            return false;
        }

        // An account deleted since the mail was sent has nothing left to unsubscribe: still a success for the visitor.
        await SetAsync(userId, optIn: false, client, ct);
        return true;
    }

    /// <summary>The only way to build a marketing mail: adds footer link and one-click unsubscribe headers.</summary>
    public MailContent BuildMail(AppUser user, string subject, string body)
    {
        var token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(Protector.Protect(user.Id.ToString("N"))));
        var baseUrl = web.Value.BaseUrl.TrimEnd('/');
        var oneClick = $"{baseUrl}/api/v1/marketing/unsubscribe?token={token}";
        var page = $"{baseUrl}/unsubscribe?token={token}";
        return new MailContent(
            user.Email!,
            subject,
            $"{body}\n\n--\nYou receive this because you opted in to news from Scentia. Unsubscribe any time: {page}",
            new Dictionary<string, string>
            {
                ["List-Unsubscribe"] = $"<{oneClick}>",
                ["List-Unsubscribe-Post"] = "List-Unsubscribe=One-Click",
            });
    }

    /// <summary>True only for accounts that opted in and have a confirmed address.</summary>
    public static bool MayReceiveMarketing(AppUser user) => user.MarketingConsentAt is not null && user.EmailConfirmed;

    private bool TryReadToken(string? token, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512)
        {
            return false;
        }

        try
        {
            var raw = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
            return Guid.TryParseExact(Protector.Unprotect(raw), "N", out userId);
        }
        catch (Exception e) when (e is FormatException or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }
}
