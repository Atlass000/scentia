using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

public sealed record UserSummary(Guid Id, string Email, string DisplayName);

/// <summary>
/// Sign-in and sign-out. Every failure looks the same to the caller (unknown address, wrong password, unconfirmed
/// address, locked account) so the endpoint cannot be used to find out who has an account (ASVS V6).
/// </summary>
public sealed class LoginService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    IAuditLog audit,
    TimeProvider clock)
{
    public const string LoginAtKey = "login_at";

    public async Task<UserSummary?> LoginAsync(string email, string password, ClientInfo client, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            // Burn the same time a real password check would, and log without keeping the address.
            _ = users.PasswordHasher.HashPassword(new AppUser(), password);
            await audit.WriteAsync(AuditTypes.LoginFailed, null, client, "unknown-address", ct);
            return null;
        }

        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            var reason = result.IsLockedOut ? "locked-out" : result.IsNotAllowed ? "not-allowed" : "bad-password";
            await audit.WriteAsync(AuditTypes.LoginFailed, user.Id, client, reason, ct);
            return null;
        }

        var properties = new AuthenticationProperties { IsPersistent = false };
        properties.Items[LoginAtKey] = clock.GetUtcNow().ToString("O");
        await signIn.SignInAsync(user, properties);
        await audit.WriteAsync(AuditTypes.LoginSucceeded, user.Id, client, null, ct);
        return new UserSummary(user.Id, user.Email!, user.DisplayName);
    }

    public async Task LogoutAsync(Guid userId, ClientInfo client, CancellationToken ct)
    {
        await signIn.SignOutAsync();
        await audit.WriteAsync(AuditTypes.Logout, userId, client, null, ct);
    }
}
