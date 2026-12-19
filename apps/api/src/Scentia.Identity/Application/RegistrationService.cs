using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Application;

/// <summary>What the visitor declared at sign-up (already validated by the caller).</summary>
public sealed record RegistrationConsent(DateOnly DateOfBirth, bool MarketingOptIn);

/// <summary>
/// Registration in two steps (ASVS V6, anti pre-hijacking): the visitor gives an address and a name; the password is
/// chosen only after following the link sent to that address. Whoever registers an address they do not own therefore
/// never learns or sets a credential for it. Responses never reveal whether an address is already registered.
/// Sign-up also records the 18+ declaration with the date of birth, acceptance of the terms and the marketing choice.
/// </summary>
public sealed class RegistrationService(
    UserManager<AppUser> users,
    IMailSender mail,
    IOptions<WebOptions> web,
    IAuditLog audit,
    IInvitationGate invitations,
    TimeProvider clock)
{
    /// <summary>False only when a closed pilot needs an invitation and the code could not be used up (another sign-up took it first).</summary>
    public async Task<bool> RegisterAsync(string email, string displayName, RegistrationConsent consent, CancellationToken cancellationToken, string? inviteCode = null)
    {
        var address = email.Trim();
        var existing = await users.FindByEmailAsync(address);
        if (existing is not null)
        {
            await NotifyExistingAsync(existing, cancellationToken);
            return true;
        }

        // Closed pilot: the code is used up only for an address that is really new.
        if (invitations.Required && !await invitations.TryConsumeAsync(inviteCode, cancellationToken))
        {
            return false;
        }

        var candidate = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = address,
            Email = address,
            DisplayName = displayName.Trim(),
            CreatedAt = clock.GetUtcNow(),
            DateOfBirth = consent.DateOfBirth,
            AgeConfirmedAt = clock.GetUtcNow(),
            TermsAcceptedAt = clock.GetUtcNow(),
            TermsVersion = LegalVersions.Terms,
            MarketingConsentAt = consent.MarketingOptIn ? clock.GetUtcNow() : null,
        };

        // No password yet: the account cannot sign in until the mailbox owner chooses one.
        var created = await users.CreateAsync(candidate);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
            {
                // Lost a race with a parallel registration of the same address.
                var winner = await users.FindByEmailAsync(address);
                if (winner is not null)
                {
                    await NotifyExistingAsync(winner, cancellationToken);
                }
            }

            return true;
        }

        await SendConfirmationAsync(candidate, cancellationToken);
        return true;
    }

    /// <summary>
    /// Confirms the address and sets the first password. Returns <see cref="PasswordOutcome.InvalidToken"/> for every
    /// link problem (unknown user, bad or expired token, account already set up) without saying which.
    /// </summary>
    public async Task<PasswordResult> ConfirmEmailAsync(
        Guid userId, string token, string password, ClientInfo client, CancellationToken cancellationToken)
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

        // A link can only ever finish a pending sign-up; it can never change the password of a finished account.
        if (user is null || user.PasswordHash is not null || user.EmailConfirmed
            || !await users.VerifyUserTokenAsync(user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<AppUser>.ConfirmEmailTokenPurpose, decoded))
        {
            return PasswordResult.Of(PasswordOutcome.InvalidToken);
        }

        // Check the password before using the link up, so a typo does not cost the user their link.
        var errors = await ValidatePasswordAsync(user, password);
        if (errors.Count > 0)
        {
            return new PasswordResult(PasswordOutcome.WeakPassword, errors);
        }

        var confirmed = await users.ConfirmEmailAsync(user, decoded);
        if (!confirmed.Succeeded)
        {
            return PasswordResult.Of(PasswordOutcome.InvalidToken);
        }

        var added = await users.AddPasswordAsync(user, password);
        if (!added.Succeeded)
        {
            return new PasswordResult(PasswordOutcome.WeakPassword, [.. added.Errors.Select(e => e.Description)]);
        }

        await audit.WriteAsync(AuditTypes.EmailConfirmed, user.Id, client, null, cancellationToken);
        return PasswordResult.Of(PasswordOutcome.Done);
    }

    private async Task<List<string>> ValidatePasswordAsync(AppUser user, string password)
    {
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            if (!result.Succeeded)
            {
                errors.AddRange(result.Errors.Select(e => e.Description));
            }
        }

        return errors;
    }

    private async Task NotifyExistingAsync(AppUser existing, CancellationToken cancellationToken)
    {
        if (!existing.EmailConfirmed)
        {
            // Sign-up never finished (lost mail?): send a fresh link. Safe because the password is chosen at the link.
            await SendConfirmationAsync(existing, cancellationToken);
            return;
        }

        await mail.SendAsync(
            new MailContent(
                existing.Email!,
                "Someone tried to create a Scentia account with your address",
                "Someone used this e-mail address to sign up for Scentia, but an account already exists.\n\nIf it was you, simply sign in or use \"forgot password\". If it was not you, no action is needed."),
            cancellationToken);
    }

    private async Task SendConfirmationAsync(AppUser user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{web.Value.BaseUrl.TrimEnd('/')}/confirm-email?userId={user.Id}&token={encoded}";
        await mail.SendAsync(
            new MailContent(
                user.Email!,
                "Confirm your Scentia account",
                $"Hello {user.DisplayName},\n\nOpen this link to confirm your e-mail address and choose a password for your Scentia account:\n{link}\n\nThe link is valid for 24 hours. If you did not sign up, you can ignore this message; no account can be used until someone follows the link."),
            cancellationToken);
    }
}

/// <summary>Closed-pilot invitation check used by sign-up (F9); implemented in Infrastructure.</summary>
public interface IInvitationGate
{
    bool Required { get; }

    Task<bool> IsUsableAsync(string? code, CancellationToken ct);

    Task<bool> TryConsumeAsync(string? code, CancellationToken ct);
}
