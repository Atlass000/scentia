using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

public sealed record UserSummary(Guid Id, string Email, string DisplayName);

public enum LoginNext
{
    /// <summary>Signed in.</summary>
    Done,

    /// <summary>Password accepted; the account must still pass its second step.</summary>
    VerifyTwoFactor,

    /// <summary>Password accepted; two-step sign-in is mandatory and must be set up first.</summary>
    SetUpTwoFactor,
}

public sealed record LoginResult(LoginNext Next, UserSummary? User);

/// <summary>
/// Sign-in and sign-out. Every failure looks the same to the caller (unknown address, wrong password, unconfirmed
/// address, locked account) so the endpoint cannot be used to find out who has an account (ASVS V6).
/// </summary>
public sealed class LoginService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    IAuditLog audit,
    Microsoft.Extensions.Options.IOptionsMonitor<TwoFactorOptions> twoFactor,
    TimeProvider clock)
{
    public const string LoginAtKey = "login_at";

    public async Task<LoginResult?> LoginAsync(string email, string password, ClientInfo client, CancellationToken ct)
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

        // The password alone never opens a session when two-step sign-in applies: it only starts a short-lived pending
        // step (its own cookie) that the second factor, or the mandatory set-up, has to finish.
        if (user.TwoFactorEnabled || twoFactor.CurrentValue.Required)
        {
            await StartPendingAsync(user);
            return new LoginResult(user.TwoFactorEnabled ? LoginNext.VerifyTwoFactor : LoginNext.SetUpTwoFactor, null);
        }

        return new LoginResult(LoginNext.Done, await CompleteAsync(user, client, ct));
    }

    /// <summary>Opens the real session once every required step is done, and drops the pending step.</summary>
    public async Task<UserSummary> CompleteAsync(AppUser user, ClientInfo client, CancellationToken ct, string? method = null)
    {
        await signIn.Context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        var properties = new AuthenticationProperties { IsPersistent = false };
        properties.Items[LoginAtKey] = clock.GetUtcNow().ToString("O");
        await signIn.SignInAsync(user, properties);
        await audit.WriteAsync(AuditTypes.LoginSucceeded, user.Id, client, method, ct);
        return new UserSummary(user.Id, user.Email!, user.DisplayName);
    }

    private async Task StartPendingAsync(AppUser user)
    {
        var identity = new System.Security.Claims.ClaimsIdentity(IdentityConstants.TwoFactorUserIdScheme);
        identity.AddClaim(new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, user.Id.ToString()));
        await signIn.Context.SignInAsync(
            IdentityConstants.TwoFactorUserIdScheme,
            new System.Security.Claims.ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false });
    }

    public async Task LogoutAsync(Guid userId, ClientInfo client, CancellationToken ct)
    {
        await signIn.SignOutAsync();

        // A copied session cookie must not survive the sign-out: changing the security stamp makes the server reject
        // every cookie issued before now (ASVS V7.4). Other devices of the same account are signed out as well.
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            await users.UpdateSecurityStampAsync(user);
        }

        await audit.WriteAsync(AuditTypes.Logout, userId, client, null, ct);
    }
}
