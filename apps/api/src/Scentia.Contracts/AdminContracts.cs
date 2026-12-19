namespace Scentia.Contracts;

// What the Admin module needs from the other modules. Each module implements the part about itself;
// Admin never touches another module's tables.

public sealed record PageOf<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record AdminFragranceRow(string Id, string Name, string House, string Status, DateTimeOffset UpdatedAt);

public sealed record AdminFragranceDetail(
    string Id, string Name, string House, int? Year, string? Concentration, string? Gender, string? Category,
    string? Family, string? Description, string Status, DateTimeOffset UpdatedAt, IReadOnlyList<string> Sources);

/// <summary>All editable fields at once (a full replace, so nothing is cleared by accident). Name and house are required.</summary>
public sealed record FragranceEdit(
    string? Name, string? House, int? Year, string? Concentration, string? Gender, string? Category, string? Family, string? Description);

public sealed record FieldChange(string Field, string? Old, string? New);

public sealed record EditResult(bool Found, IReadOnlyList<string> Errors, IReadOnlyList<FieldChange> Changes)
{
    public bool Ok => Found && Errors.Count == 0;
}

public sealed record CatalogStats(int Published, int Hidden);

public interface ICatalogAdmin
{
    Task<PageOf<AdminFragranceRow>> SearchAsync(string? query, string? status, int page, int pageSize, CancellationToken ct);

    Task<AdminFragranceDetail?> GetAsync(string id, CancellationToken ct);

    /// <summary>Hides or publishes a fragrance. Returns false when it does not exist.</summary>
    Task<bool> SetHiddenAsync(string id, bool hidden, CancellationToken ct);

    Task<EditResult> UpdateAsync(string id, FragranceEdit edit, CancellationToken ct);

    Task<CatalogStats> GetStatsAsync(CancellationToken ct);
}

public sealed record AdminUserRow(Guid Id, string Email, string DisplayName, bool EmailConfirmed, bool Locked, bool IsAdmin, DateTimeOffset CreatedAt);

public sealed record UserStats(int Total, int Confirmed, int Locked);

public interface IUserAdmin
{
    Task<PageOf<AdminUserRow>> SearchAsync(string? query, int page, int pageSize, CancellationToken ct);

    Task<AdminUserRow?> GetAsync(Guid id, CancellationToken ct);

    Task<bool> IsAdminAsync(Guid userId, CancellationToken ct);

    /// <summary>Checks the password (a wrong one counts towards the normal lockout).</summary>
    Task<bool> VerifyPasswordAsync(Guid userId, string? password, CancellationToken ct);

    /// <summary>Locks the account (no sign-in) and ends all its sessions. False when the user does not exist.</summary>
    Task<bool> LockAsync(Guid userId, CancellationToken ct);

    Task<bool> UnlockAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Switches the user's two-step sign-in off, drops the secret and recovery codes and ends all sessions. The user
    /// must set it up again at the next sign-in. For a user who lost the device and the recovery codes.
    /// </summary>
    Task<bool> ResetTwoFactorAsync(Guid userId, CancellationToken ct);

    /// <summary>Ends all sessions of the user (new security stamp).</summary>
    Task<bool> SignOutEverywhereAsync(Guid userId, CancellationToken ct);

    /// <summary>Makes exactly the confirmed accounts with these e-mail addresses admins. Returns how many were granted and revoked.</summary>
    Task<(int Granted, int Revoked)> ApplyAdminListAsync(IReadOnlyCollection<string> emails, CancellationToken ct);

    Task<UserStats> GetStatsAsync(CancellationToken ct);
}

public sealed record PlanCount(string Plan, string Status, int Count);

public sealed record UserPlanSummary(string Plan, string Status, DateTimeOffset? EndsAt);

public interface IBillingAdmin
{
    Task<IReadOnlyList<PlanCount>> CountSubscriptionsAsync(CancellationToken ct);

    Task<UserPlanSummary> GetUserPlanAsync(Guid userId, CancellationToken ct);
}

public sealed record UserReferralSummary(bool Redeemed, bool RewardPending, int Uses, int RewardDaysEarned, DateTimeOffset? GrantEndsAt);

public interface IReferralAdmin
{
    Task<UserReferralSummary> GetUserAsync(Guid userId, CancellationToken ct);

    Task<int> CountRunningGrantsAsync(CancellationToken ct);
}

public sealed record ModuleHealth(string Module, bool DatabaseReachable, int PendingMigrations);

/// <summary>Each module reports whether its database is reachable and fully migrated (shown on the admin dashboard).</summary>
public interface IModuleHealth
{
    Task<ModuleHealth> CheckAsync(CancellationToken ct);
}

public sealed record V2MigrationResult(int Scanned, int FragrancesAdded, int VariantsAdded, int BrandsAdded, int ProvenanceAdded, int WithoutSource);

public sealed record QualityReport(
    int V1Records,
    int V2Records,
    int MissingInV2,
    IReadOnlyList<string> WithoutSource,
    IReadOnlyList<IReadOnlyList<string>> DuplicateCandidates,
    int RecordsWithUnmappedNotes,
    int StaleCacheEntries);

/// <summary>Implemented by Catalog: the v1 to v2 copy (F2) and the data-quality report the F2 gate needs.</summary>
public interface ICatalogQuality
{
    /// <summary>Copies every v1 record into the v2 tables. Safe to run again: rows that exist are left alone.</summary>
    Task<V2MigrationResult> MigrateToV2Async(CancellationToken ct);

    Task<QualityReport> ReportAsync(CancellationToken ct);
}

public sealed record ReviewRow(string Id, string Name, string Brand, string Status, DateTimeOffset UpdatedAt);

public enum ReviewOutcome { Ok, NotFound, InvalidTransition, SameRecord }

/// <summary>Implemented by Catalog: the draft, in review, published workflow and merging of duplicates (F2).</summary>
public interface ICatalogReview
{
    /// <summary>Records in one status (draft, in_review, published, hidden), oldest change first.</summary>
    Task<PageOf<ReviewRow>> ListAsync(string status, int page, int pageSize, CancellationToken ct);

    /// <summary>Moves a record to a new status. Allowed: draft to in_review, in_review to published or back to draft, published or draft to hidden, hidden to draft.</summary>
    Task<ReviewOutcome> SetStatusAsync(string id, string target, CancellationToken ct);

    /// <summary>Folds a duplicate into another record: variants and provenance move, the duplicate is hidden and its id points to the target.</summary>
    Task<ReviewOutcome> MergeAsync(string duplicateId, string targetId, CancellationToken ct);
}

public sealed record ModerationRow(string Kind, Guid Id, string FragranceId, string Nickname, int? Stars, string Text, string Status, int ReportCount, DateTimeOffset CreatedAt);

public enum ModerationOutcome { Ok, NotFound, InvalidTransition, InvalidReason }

public static class ModerationActions
{
    public const string Approve = "approve";
    public const string Reject = "reject";
    public const string Hide = "hide";
    public const string Restore = "restore";

    public static bool Known(string? action) => action is Approve or Reject or Hide or Restore;

    /// <summary>Actions that take content away from the public need the admin's password again.</summary>
    public static bool Removes(string action) => action is Reject or Hide;
}

/// <summary>Implemented by Community: the review moderation queue (F5). "pending" are held reviews, "reported" are published ones with open reports, "hidden" are items taken down (by a moderator or automatically after enough reports) that can be restored.</summary>
public interface ICommunityModeration
{
    Task<PageOf<ModerationRow>> ListAsync(string view, int page, int pageSize, CancellationToken ct);

    /// <summary>Actions: approve (pending to published), reject (pending to rejected), hide (published to hidden), restore (hidden to published). Reject and hide need a reason category.</summary>
    Task<ModerationOutcome> DecideAsync(Guid id, string action, string? reason, CancellationToken ct);
}

/// <summary>One pilot invitation as the admin sees it. The code itself is never stored or shown again after it was created.</summary>
public sealed record InvitationRow(Guid Id, string? Note, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt);

public sealed record InvitationBatch(IReadOnlyList<string> Codes, DateTimeOffset ExpiresAt);

/// <summary>Implemented by Identity: invitation codes for the closed pilot (F9).</summary>
public interface IInvitationAdmin
{
    Task<InvitationBatch> CreateAsync(int count, int days, string? note, CancellationToken ct);

    Task<IReadOnlyList<InvitationRow>> ListAsync(CancellationToken ct);
}
