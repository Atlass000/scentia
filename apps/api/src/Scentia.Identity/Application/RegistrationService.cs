using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

/// <summary>
/// Registration and e-mail confirmation. Responses never reveal whether an address is already registered
/// (ASVS V6 account enumeration): the caller always gets the same outcome and the real user is told by e-mail.
/// </summary>
public sealed class RegistrationService(
    UserManager<AppUser> users,
    IMailSender mail,
    IOptions<WebOptions> web,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<RegistrationResult> RegisterAsync(
        string email, string password, string displayName, CancellationToken cancellationToken)
    {
        var address = email.Trim();
        var candidate = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = address,
            Email = address,
            DisplayName = displayName.Trim(),
            CreatedAt = clock.GetUtcNow(),
        };

        // Judge the password first and independently of the address, so a weak password gives the same answer
        // for new and existing addresses.
        var passwordErrors = await ValidatePasswordAsync(candidate, password);
        if (passwordErrors.Count > 0)
        {
            return RegistrationResult.InvalidPassword(passwordErrors);
        }

        var existing = await users.FindByEmailAsync(address);
        if (existing is not null)
        {
            await NotifyAlreadyRegisteredAsync(existing, password, candidate, cancellationToken);
            return RegistrationResult.Accepted;
        }

        var created = await users.CreateAsync(candidate, password);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
            {
                // Lost a race with a parallel registration of the same address.
                var winner = await users.FindByEmailAsync(address);
                if (winner is not null)
                {
                    await NotifyAlreadyRegisteredAsync(winner, password, candidate, cancellationToken);
                }

                return RegistrationResult.Accepted;
            }

            return RegistrationResult.InvalidPassword(created.Errors.Select(e => e.Description).ToList());
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(candidate);
        var link = ConfirmationLink(candidate.Id, token);
        await mail.SendAsync(
            new MailContent(
                address,
                "Confirm your Scentia account",
                $"Hello {candidate.DisplayName},\n\nPlease confirm your e-mail address to finish creating your Scentia account:\n{link}\n\nThe link is valid for 24 hours. If you did not sign up, you can ignore this message."),
            cancellationToken);

        return RegistrationResult.Accepted;
    }

    /// <summary>Confirms an address. Returns false for any problem, without saying which.</summary>
    public async Task<bool> ConfirmEmailAsync(Guid userId, string token, ClientInfo client, CancellationToken cancellationToken)
    {
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return false;
        }

        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var result = await users.ConfirmEmailAsync(user, decoded);
        if (result.Succeeded)
        {
            await audit.WriteAsync(AuditTypes.EmailConfirmed, user.Id, client, null, cancellationToken);
        }

        return result.Succeeded;
    }

    private async Task<List<string>> ValidatePasswordAsync(AppUser candidate, string password)
    {
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, candidate, password);
            if (!result.Succeeded)
            {
                errors.AddRange(result.Errors.Select(e => e.Description));
            }
        }

        return errors;
    }

    private async Task NotifyAlreadyRegisteredAsync(
        AppUser existing, string password, AppUser candidate, CancellationToken cancellationToken)
    {
        // Same expensive work as a real registration so response time does not give the address away.
        _ = users.PasswordHasher.HashPassword(candidate, password);
        await mail.SendAsync(
            new MailContent(
                existing.Email!,
                "Someone tried to create a Scentia account with your address",
                "Someone used this e-mail address to sign up for Scentia, but an account already exists.\n\nIf it was you, simply sign in or use \"forgot password\". If it was not you, no action is needed."),
            cancellationToken);
    }

    private string ConfirmationLink(Guid userId, string token)
    {
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        return $"{web.Value.BaseUrl.TrimEnd('/')}/confirm-email?userId={userId}&token={encoded}";
    }
}
