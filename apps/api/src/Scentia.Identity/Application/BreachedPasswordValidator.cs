using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

/// <summary>Asks whether a password is known from data breaches. Null means "could not find out".</summary>
public interface IBreachedPasswordChecker
{
    Task<bool?> IsBreachedAsync(string password, CancellationToken cancellationToken);
}

/// <summary>Used when the check is switched off (tests, offline development).</summary>
public sealed class NoBreachedPasswordChecker : IBreachedPasswordChecker
{
    public Task<bool?> IsBreachedAsync(string password, CancellationToken cancellationToken) => Task.FromResult<bool?>(false);
}

/// <summary>
/// Rejects passwords that appear in known breaches (ASVS V6.2.4). When the lookup fails the password is accepted:
/// the length rule and the common-password list still apply, and sign-up must not depend on a third party.
/// </summary>
public sealed class BreachedPasswordValidator(IBreachedPasswordChecker checker, ILogger<BreachedPasswordValidator> logger)
    : IPasswordValidator<AppUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return IdentityResult.Success;
        }

        var breached = await checker.IsBreachedAsync(password, CancellationToken.None);
        if (breached is null)
        {
            logger.LogWarning("Breached-password lookup unavailable; password accepted on the other rules.");
            return IdentityResult.Success;
        }

        return breached.Value
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordBreached",
                Description = "This password appeared in a data breach. Choose another one.",
            })
            : IdentityResult.Success;
    }
}
