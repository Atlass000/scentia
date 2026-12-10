using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

public sealed record TwoFactorSetup(string SharedKey, string OtpAuthUri);

public enum SecondFactorOutcome
{
    Done,
    Failed,
}

/// <summary>
/// Two-step sign-in with an authenticator app (TOTP) and single-use recovery codes. The secret is encrypted at rest,
/// a code works once, wrong codes count toward the same lockout as wrong passwords, and recovery codes are stored
/// only as hashes.
/// </summary>
public sealed class TwoFactorService(
    UserManager<AppUser> users,
    IDataProtectionProvider protection,
    IRecoveryCodeStore codes,
    IAuditLog audit,
    IMailSender mail,
    IOptionsMonitor<TwoFactorOptions> options,
    TimeProvider clock)
{
    private const int RecoveryCodeCount = 10;
    private const string RecoveryAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private IDataProtector Protector => protection.CreateProtector("Scentia.Totp.v1");

    /// <summary>Starts (or restarts) enrolment: a fresh secret that only counts once the user proves they hold it.</summary>
    public async Task<TwoFactorSetup?> BeginSetupAsync(AppUser user)
    {
        if (user.TwoFactorEnabled)
        {
            return null;
        }

        var secret = Totp.NewSecret();
        user.TotpSecret = Protector.Protect(secret);
        user.TotpLastStep = 0;
        var saved = await users.UpdateAsync(user);
        if (!saved.Succeeded)
        {
            return null;
        }

        var issuer = Uri.EscapeDataString(options.CurrentValue.Issuer);
        var label = Uri.EscapeDataString(user.Email!);
        return new TwoFactorSetup(
            string.Join(' ', Enumerable.Range(0, secret.Length / 4).Select(i => secret.Substring(i * 4, 4))),
            $"otpauth://totp/{issuer}:{label}?secret={secret}&issuer={issuer}&algorithm=SHA1&digits=6&period=30");
    }

    /// <summary>Confirms enrolment with a first code, switches two-step on and returns the recovery codes (shown once).</summary>
    public async Task<IReadOnlyList<string>?> EnableAsync(AppUser user, string? code, ClientInfo client, CancellationToken ct)
    {
        if (user.TwoFactorEnabled || user.TotpSecret is null || await users.IsLockedOutAsync(user))
        {
            return null;
        }

        if (!await CheckCodeAsync(user, code))
        {
            await RecordFailureAsync(user, client, "enrol", ct);
            return null;
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        await users.ResetAccessFailedCountAsync(user);
        var fresh = await NewRecoveryCodesAsync(user, ct);
        await audit.WriteAsync(AuditTypes.TwoFactorEnabled, user.Id, client, null, ct);
        return fresh;
    }

    /// <summary>Second step of sign-in: an authenticator code or a recovery code.</summary>
    public async Task<SecondFactorOutcome> VerifyAsync(AppUser user, string? code, string? recoveryCode, ClientInfo client, CancellationToken ct)
    {
        if (!user.TwoFactorEnabled || user.TotpSecret is null || await users.IsLockedOutAsync(user))
        {
            return SecondFactorOutcome.Failed;
        }

        if (!string.IsNullOrWhiteSpace(recoveryCode))
        {
            if (await codes.TryRedeemAsync(user.Id, HashRecoveryCode(recoveryCode), ct))
            {
                await users.ResetAccessFailedCountAsync(user);
                await audit.WriteAsync(AuditTypes.RecoveryCodeUsed, user.Id, client, null, ct);
                await TryNotifyAsync(user, "A Scentia recovery code was used",
                    "A recovery code was used to sign in to your Scentia account. If this was you, no action is needed. If not, change your password now and generate new recovery codes.", ct);
                return SecondFactorOutcome.Done;
            }

            await RecordFailureAsync(user, client, "recovery", ct);
            return SecondFactorOutcome.Failed;
        }

        if (await CheckCodeAsync(user, code))
        {
            await users.ResetAccessFailedCountAsync(user);
            return SecondFactorOutcome.Done;
        }

        await RecordFailureAsync(user, client, "code", ct);
        return SecondFactorOutcome.Failed;
    }

    public async Task<IReadOnlyList<string>?> RegenerateRecoveryCodesAsync(AppUser user, string password, ClientInfo client, CancellationToken ct)
    {
        if (!user.TwoFactorEnabled || !await users.CheckPasswordAsync(user, password))
        {
            return null;
        }

        var fresh = await NewRecoveryCodesAsync(user, ct);
        await audit.WriteAsync(AuditTypes.RecoveryCodesRegenerated, user.Id, client, null, ct);
        await TryNotifyAsync(user, "New Scentia recovery codes were created",
            "New recovery codes were created for your Scentia account and the old ones no longer work. If this was not you, change your password now.", ct);
        return fresh;
    }

    public Task<int> RecoveryCodesLeftAsync(Guid userId, CancellationToken ct) => codes.CountUnusedAsync(userId, ct);

    /// <summary>Hash of a recovery code, ignoring case, spaces and dashes. The codes carry 80 bits, so a plain hash is enough.</summary>
    public static string HashRecoveryCode(string code)
    {
        var normalized = new string(code.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private async Task<bool> CheckCodeAsync(AppUser user, string? code)
    {
        if (user.TotpSecret is null)
        {
            return false;
        }

        string secret;
        try
        {
            secret = Protector.Unprotect(user.TotpSecret);
        }
        catch (CryptographicException)
        {
            return false;
        }

        if (!Totp.TryMatch(secret, code, clock.GetUtcNow(), user.TotpLastStep, out var step))
        {
            return false;
        }

        // The user row carries a concurrency stamp: of two parallel uses of the same code only one update succeeds.
        user.TotpLastStep = step;
        return (await users.UpdateAsync(user)).Succeeded;
    }

    private async Task RecordFailureAsync(AppUser user, ClientInfo client, string kind, CancellationToken ct)
    {
        await users.AccessFailedAsync(user);
        await audit.WriteAsync(AuditTypes.TwoFactorFailed, user.Id, client, kind, ct);
    }

    private async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(AppUser user, CancellationToken ct)
    {
        var plain = Enumerable.Range(0, RecoveryCodeCount).Select(_ => NewRecoveryCode()).ToList();
        await codes.ReplaceAsync(user.Id, [.. plain.Select(HashRecoveryCode)], ct);
        return plain;
    }

    private static string NewRecoveryCode()
    {
        var chars = Enumerable.Range(0, 16).Select(_ => RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)]).ToArray();
        return string.Join('-', Enumerable.Range(0, 4).Select(i => new string(chars, i * 4, 4)));
    }

    private async Task TryNotifyAsync(AppUser user, string subject, string body, CancellationToken ct)
    {
        try
        {
            await mail.SendAsync(new MailContent(user.Email!, subject, body), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A mail outage must not lock the owner out of their own account.
        }
    }
}
