using Microsoft.AspNetCore.Identity;

namespace Scentia.Identity.Domain;

/// <summary>
/// A registered user. Identity is a generic subdomain, so the entity builds on ASP.NET Core Identity
/// instead of reinventing credentials, lockout and token handling (see ADR-020).
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Date of birth given at sign-up; the service is for adults only (18+).</summary>
    public DateOnly? DateOfBirth { get; set; }

    public DateTimeOffset? AgeConfirmedAt { get; set; }

    public DateTimeOffset? TermsAcceptedAt { get; set; }

    /// <summary>Which version of the terms was accepted (see <see cref="LegalVersions.Terms"/>).</summary>
    public string? TermsVersion { get; set; }

    /// <summary>Set only when the person opted in to marketing e-mail; null means no consent.</summary>
    public DateTimeOffset? MarketingConsentAt { get; set; }

    /// <summary>Authenticator-app secret (base32), encrypted with Data Protection. Set during enrolment, active once <c>TwoFactorEnabled</c>.</summary>
    public string? TotpSecret { get; set; }

    /// <summary>Time step of the last accepted code: a code can be used once (ASVS V6.5).</summary>
    public long TotpLastStep { get; set; }
}

/// <summary>A single-use recovery code. Only a hash is stored.</summary>
public sealed class RecoveryCode
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>A pilot invitation. Only the hash of the code is kept; it is not linked to the account that used it.</summary>
public sealed class Invitation
{
    public Guid Id { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}

public static class LegalVersions
{
    public const string Terms = "2026-12-10";

    public const int MinimumAge = 18;
}
