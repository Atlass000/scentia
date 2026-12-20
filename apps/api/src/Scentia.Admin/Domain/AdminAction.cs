namespace Scentia.Admin.Domain;

/// <summary>One thing an admin did or looked at. Append-only: nothing in the code updates or deletes these rows.</summary>
public sealed class AdminAction
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid AdminId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;

    /// <summary>Field names and old/new values of an edit. Never passwords, tokens or other secrets.</summary>
    public string? Detail { get; set; }
}

public static class AdminActions
{
    public const string InvitationsCreate = "invitations.create";
    public const string CatalogHide = "catalog.hide";
    public const string CatalogUnhide = "catalog.unhide";
    public const string CatalogEdit = "catalog.edit";
    public const string CatalogMigrateV2 = "catalog.migrate_v2";
    public const string CatalogReviewStatus = "catalog.review_status";
    public const string CatalogMerge = "catalog.merge";
    public const string CommunityModerate = "community.moderate";
    public const string SellerCreate = "seller.create";
    public const string SellerStatus = "seller.status";
    public const string FeedSave = "feed.save";
    public const string OfferSave = "offer.save";
    public const string OfferRemove = "offer.remove";
    public const string MatchConfirm = "match.confirm";
    public const string MatchReject = "match.reject";
    public const string MatchReopen = "match.reopen";
    public const string MatchRevoke = "match.revoke";
    public const string SellerHistory = "seller.history";
    public const string SellerNote = "seller.note";
    public const string PointRetract = "price_point.retract";
    public const string StagingApprove = "staging.approve";
    public const string StagingReject = "staging.reject";
    public const string StagingImport = "staging.import";
    public const string UserView = "user.view";
    public const string UserLock = "user.lock";
    public const string UserUnlock = "user.unlock";
    public const string UserSignOut = "user.sign_out";
    public const string UserResetTwoFactor = "user.reset_two_factor";
}
