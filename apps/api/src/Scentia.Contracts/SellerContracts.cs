namespace Scentia.Contracts;

public sealed record SellerRow(string Id, string Name, string SiteUrl, string SourceType, string Status, string? Note, int Offers, DateTimeOffset CreatedAt, bool KeepHistory = false);

public sealed record SellerInput(string? Name, string? SiteUrl, string? Note);

public sealed record SellerResult(string? Id, IReadOnlyList<string> Errors)
{
    public bool Ok => Id is not null && Errors.Count == 0;
}

public sealed record AdminVariant(string Id, string? Concentration, string? Edition);

public sealed record AdminOffer(string Id, string VariantId, string SellerId, string Seller, string Url, decimal? Price, string? Currency,
    int? SizeMl, string Source, bool Sponsored, bool? InStock, DateTimeOffset CheckedAt, string Freshness);

public sealed record FragranceOffers(IReadOnlyList<AdminVariant> Variants, IReadOnlyList<AdminOffer> Offers);

/// <summary>One price typed by an admin. Saving the same variant, seller and size again replaces the old row and renews its check time.</summary>
public sealed record OfferInput(string? VariantId, string? SellerId, string? Url, decimal? Price, int? SizeMl, bool? InStock, bool? Sponsored);

public sealed record OfferResult(bool Found, string? Id, IReadOnlyList<string> Errors)
{
    public bool Ok => Found && Id is not null && Errors.Count == 0;
}

public sealed record FeedRunRow(DateTimeOffset At, string Status, int Rows, int Updated, int Unmatched, int Rejected, int Held, int Removed, int MatchedByName = 0, int Queued = 0);

public sealed record FeedRow2(string Id, string SellerId, string Url, bool Enabled, DateTimeOffset? LastRunAt, string? LastStatus, IReadOnlyList<FeedRunRow> Runs);

/// <summary>One suggested variant for a queued feed row. <c>Reasons</c> are fixed codes (same_brand, same_name, name_close, concentration_differs).</summary>
public sealed record MatchOptionRow(string VariantId, string Label, double Confidence, IReadOnlyList<string> Reasons);

/// <summary>A shop row waiting for a human (or decided, or expired). Nothing here is a person's data.</summary>
public sealed record MatchRow(Guid Id, string SellerId, string FeedBrand, string FeedName, int? SizeMl, string Url, decimal? Price, string Status,
    IReadOnlyList<MatchOptionRow> Candidates, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt);

/// <summary>A rule an admin confirmed: this shop row is this variant.</summary>
public sealed record FeedMatchRule(Guid Id, string SellerId, string FeedBrand, string FeedName, int? SizeMl, string VariantId, string Label, DateTimeOffset CreatedAt);

public enum MatchOutcome { Ok, NotFound, Invalid, Conflict }

/// <summary>One stored price point, for an admin who has to retract a wrong one.</summary>
public sealed record AdminPricePoint(long Id, string VariantId, string SellerId, int SizeMl, decimal Price, DateTimeOffset SeenAt, string Source, bool Retracted);

/// <summary>Implemented by Catalog: sellers and their offers, for the admin panel (F7).</summary>
public interface ISellerAdmin
{
    Task<IReadOnlyList<SellerRow>> ListSellersAsync(CancellationToken ct);

    Task<SellerResult> CreateSellerAsync(SellerInput input, CancellationToken ct);

    /// <summary>Pauses (<c>paused</c>) or reactivates (<c>active</c>) a seller; its offers disappear from public pages while paused.</summary>
    Task<bool> SetSellerStatusAsync(string id, string status, CancellationToken ct);

    Task<FragranceOffers?> GetOffersAsync(string fragranceId, CancellationToken ct);

    Task<OfferResult> SaveOfferAsync(OfferInput input, CancellationToken ct);

    Task<bool> RemoveOfferAsync(string offerId, CancellationToken ct);

    Task<IReadOnlyList<FeedRow2>> ListFeedsAsync(CancellationToken ct);

    /// <summary>Sets the one price feed of a shop. Null when the shop is unknown; errors when the address is not https on the shop's own site.</summary>
    Task<SellerResult> SaveFeedAsync(string sellerId, string? url, bool enabled, CancellationToken ct);

    /// <summary>Queued feed rows, newest first (status <c>pending</c>, <c>confirmed</c>, <c>rejected</c>, <c>expired</c>; null means all), at most 200.</summary>
    Task<IReadOnlyList<MatchRow>> ListMatchesAsync(string? status, string? sellerId, CancellationToken ct);

    /// <summary>Confirms a pending row as one of its candidates. Creates the rule the next feed run uses.</summary>
    Task<MatchOutcome> ConfirmMatchAsync(Guid id, string? variantId, Guid adminId, CancellationToken ct);

    /// <summary>"None of these": the row is not queued again until its text changes.</summary>
    Task<MatchOutcome> RejectMatchAsync(Guid id, Guid adminId, CancellationToken ct);

    /// <summary>Puts a rejected or expired row back in the queue.</summary>
    Task<MatchOutcome> ReopenMatchAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<FeedMatchRule>> ListFeedMatchesAsync(CancellationToken ct);

    /// <summary>Removes a confirmed rule and the offer it made.</summary>
    Task<bool> RevokeFeedMatchAsync(Guid id, CancellationToken ct);

    /// <summary>Allows (or stops) keeping a shop's price history; allowing needs a saved note that says where the shop's written answer is (else <c>Invalid</c>). Stopping deletes the points already stored.</summary>
    Task<MatchOutcome> SetSellerHistoryAsync(string id, bool keep, CancellationToken ct);

    /// <summary>Saves the note that says where the shop's written answer is. Too long or with control characters is <c>Invalid</c>; clearing it while history is kept is <c>Conflict</c> (stop history first).</summary>
    Task<MatchOutcome> SetSellerNoteAsync(string id, string? note, CancellationToken ct);

    Task<IReadOnlyList<AdminPricePoint>> ListPricePointsAsync(string fragranceId, CancellationToken ct);

    /// <summary>Flags a point as wrong; the public display ignores it.</summary>
    Task<bool> RetractPricePointAsync(long id, CancellationToken ct);
}
