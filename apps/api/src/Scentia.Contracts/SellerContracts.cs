namespace Scentia.Contracts;

public sealed record SellerRow(string Id, string Name, string SiteUrl, string SourceType, string Status, string? Note, int Offers, DateTimeOffset CreatedAt);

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

public sealed record FeedRunRow(DateTimeOffset At, string Status, int Rows, int Updated, int Unmatched, int Rejected, int Held, int Removed);

public sealed record FeedRow2(string Id, string SellerId, string Url, bool Enabled, DateTimeOffset? LastRunAt, string? LastStatus, IReadOnlyList<FeedRunRow> Runs);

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
}
