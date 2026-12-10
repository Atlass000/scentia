using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Scentia.Contracts;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

public enum PasswordOutcome
{
    Done,
    BadCredentials,
    InvalidToken,
    WeakPassword,
}

public sealed record PasswordResult(PasswordOutcome Outcome, IReadOnlyList<string> Errors)
{
    public static PasswordResult Of(PasswordOutcome outcome) => new(outcome, []);
}

/// <summary>
/// Password reset, password change and account deletion. Reset requests never reveal whether an address has an
/// account (ASVS V6); every credential change invalidates other sessions through the security stamp (ASVS V7).
/// </summary>
public sealed class AccountService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    IMailSender mail,
    IOptions<WebOptions> web,
    IAuditLog audit,
    IEnumerable<IUserDataEraser> erasers)
{
    public async Task RequestPasswordResetAsync(string email, ClientInfo client, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || !await users.IsEmailConfirmedAsync(user))
        {
            return;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{web.Value.BaseUrl.TrimEnd('/')}/reset-password?userId={user.Id}&token={encoded}";
        await mail.SendAsync(
            new MailContent(
                user.Email!,
                "Reset your Scentia password",
                $"We received a request to reset your Scentia password:\n{link}\n\nThe link is valid for 1 hour and works once. If you did not ask for this, you can ignore this message; your password has not changed."),
            ct);
        await audit.WriteAsync(AuditTypes.PasswordResetRequested, user.Id, client, null, ct);
    }

    public async Task<PasswordResult> ResetPasswordAsync(
        Guid userId, string token, string newPassword, ClientInfo client, CancellationToken ct)
    {
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return PasswordResult.Of(PasswordOutcome.InvalidToken);
        }

        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return PasswordResult.Of(PasswordOutcome.InvalidToken);
        }

        var result = await users.ResetPasswordAsync(user, decoded, newPassword);
        if (result.Succeeded)
        {
            // A reset also clears a lockout: the owner proved control of the mailbox.
            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);
            await audit.WriteAsync(AuditTypes.PasswordReset, user.Id, client, null, ct);
            return PasswordResult.Of(PasswordOutcome.Done);
        }

        if (result.Errors.Any(e => e.Code == "InvalidToken"))
        {
            return PasswordResult.Of(PasswordOutcome.InvalidToken);
        }

        return new PasswordResult(PasswordOutcome.WeakPassword, [.. result.Errors.Select(e => e.Description)]);
    }

    public async Task<PasswordResult> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, ClientInfo client, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !await VerifyAsync(user, currentPassword))
        {
            return PasswordResult.Of(PasswordOutcome.BadCredentials);
        }

        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return new PasswordResult(PasswordOutcome.WeakPassword, [.. result.Errors.Select(e => e.Description)]);
        }

        // The security stamp changed: every other session is dead, keep this one.
        await signIn.RefreshSignInAsync(user);
        await audit.WriteAsync(AuditTypes.PasswordChanged, user.Id, client, null, ct);
        return PasswordResult.Of(PasswordOutcome.Done);
    }

    public async Task<bool> DeleteAccountAsync(Guid userId, string password, ClientInfo client, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !await VerifyAsync(user, password))
        {
            return false;
        }

        // Every module erases its own data first. A failure leaves the account in place so the user can simply try again.
        foreach (var eraser in erasers)
        {
            await eraser.EraseAsync(user.Id, ct);
        }

        var deleted = await users.DeleteAsync(user);
        if (!deleted.Succeeded)
        {
            return false;
        }

        await signIn.SignOutAsync();
        // Erasure: IP addresses and browser strings are personal data. The rows keep only the opaque id.
        await audit.ForgetClientDataAsync(user.Id, ct);
        await audit.WriteAsync(AuditTypes.AccountDeleted, user.Id, new ClientInfo(null, null), null, ct);
        return true;
    }

    // Counts failures towards lockout, so a stolen session cannot be used to guess the password.
    private async Task<bool> VerifyAsync(AppUser user, string password) =>
        (await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded;
}
