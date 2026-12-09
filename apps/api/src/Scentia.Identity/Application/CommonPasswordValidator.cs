using Microsoft.AspNetCore.Identity;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

/// <summary>
/// Rejects passwords that are on a list of very common ones or built from the user's own address or name
/// (ASVS V6.2). A breached-password service can be added later; this list keeps the check offline.
/// </summary>
public sealed class CommonPasswordValidator : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "password", "password1", "password12", "password123", "password1234", "passwordpassword", "pass1234word",
        "123456", "1234567", "12345678", "123456789", "1234567890", "12345678910", "123456789012", "1234567890123",
        "12345678901234", "111111111111", "000000000000", "123123123123", "123412341234", "112233445566",
        "qwerty", "qwerty123", "qwertyuiop", "qwertyuiopasdf", "qwertyuiopasdfghjkl", "qwertyuiop123",
        "qwertyqwerty", "asdfghjkl", "asdfghjklqwerty", "asdfasdfasdf", "zxcvbnm", "zxcvbnmasdfgh",
        "1q2w3e4r", "1q2w3e4r5t", "1q2w3e4r5t6y", "1qaz2wsx3edc", "q1w2e3r4t5y6", "abcdefghijkl", "abcd1234abcd",
        "iloveyou", "iloveyou123", "iloveyouiloveyou", "ilovemyself", "letmein", "letmein123", "letmeinletmein",
        "welcome", "welcome123", "welcome1234", "welcometoscentia", "admin123", "administrator", "adminadmin",
        "adminpassword", "changeme", "changeme123", "changemechangeme", "monkey", "dragon", "football", "baseball",
        "sunshine", "princess", "superman", "trustno1", "trustnobody1", "passw0rd", "passw0rd123", "p@ssw0rd",
        "p@ssw0rd123", "p@ssword123", "scentia", "scentia123", "scentiascentia", "perfume", "perfume123",
        "perfumeperfume", "fragrance", "fragrance123", "turkiye", "turkiye123", "istanbul", "istanbul34",
        "galatasaray", "fenerbahce", "besiktas", "trabzonspor", "sifre123456", "parola123456", "sifresifresifre",
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return Task.FromResult(IdentityResult.Success); // length rule reports this
        }

        var lowered = password.ToLowerInvariant();
        var errors = new List<IdentityError>();

        if (Common.Contains(lowered) || lowered.Distinct().Count() <= 2)
        {
            errors.Add(new IdentityError { Code = "PasswordTooCommon", Description = "Choose a less common password." });
        }
        else if (ContainsPersonalData(lowered, user))
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordContainsPersonalData",
                Description = "Do not use your e-mail address or name in the password.",
            });
        }

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]));
    }

    private static bool ContainsPersonalData(string lowered, AppUser user)
    {
        var local = user.Email?.Split('@')[0].ToLowerInvariant();
        if (!string.IsNullOrEmpty(local) && local.Length >= 4 && lowered.Contains(local, StringComparison.Ordinal))
        {
            return true;
        }

        var name = user.DisplayName.Trim().ToLowerInvariant();
        return name.Length >= 4 && lowered.Contains(name, StringComparison.Ordinal);
    }
}
