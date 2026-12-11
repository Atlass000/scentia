namespace Scentia.Identity.Domain;

/// <summary>A security-relevant event (ASVS V16). Contains no passwords, tokens or e-mail addresses.</summary>
public sealed class AuditEvent
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    public string Type { get; set; } = string.Empty;

    public Guid? UserId { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? Detail { get; set; }
}

public static class AuditTypes
{
    public const string LoginSucceeded = "login_succeeded";
    public const string LoginFailed = "login_failed";
    public const string Logout = "logout";
    public const string EmailConfirmed = "email_confirmed";
    public const string PasswordChanged = "password_changed";
    public const string PasswordResetRequested = "password_reset_requested";
    public const string PasswordReset = "password_reset";
    public const string AccountDeleted = "account_deleted";
    public const string TwoFactorEnabled = "two_factor_enabled";
    public const string TwoFactorFailed = "two_factor_failed";
    public const string RecoveryCodeUsed = "recovery_code_used";
    public const string RecoveryCodesRegenerated = "recovery_codes_regenerated";
    public const string MarketingOptedIn = "marketing_opted_in";
    public const string MarketingOptedOut = "marketing_opted_out";
}
