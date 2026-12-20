namespace Scentia.Catalog.Domain;

/// <summary>A feed row whose brand and name look like one or more of our variants but not exactly. A human decides; it is never linked by itself.</summary>
public sealed class MatchCandidate
{
    public Guid Id { get; set; }
    public string SellerId { get; set; } = "";

    /// <summary>Hash of shop, normalised brand, normalised name and size: the same shop row gets the same key on every run.</summary>
    public string RowKey { get; set; } = "";

    public string FeedBrand { get; set; } = "";
    public string FeedName { get; set; } = "";
    public int? SizeMl { get; set; }
    public string Url { get; set; } = "";
    public decimal? Price { get; set; }

    /// <summary>JSON list of up to 3 <c>{variantId, confidence, reasons[]}</c>.</summary>
    public string Candidates { get; set; } = "[]";

    /// <summary><c>pending</c>, <c>confirmed</c>, <c>rejected</c> or <c>expired</c>.</summary>
    public string Status { get; set; } = MatchStatus.Pending;

    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}

public static class MatchStatus
{
    public const string Pending = "pending";
    public const string Confirmed = "confirmed";
    public const string Rejected = "rejected";
    public const string Expired = "expired";

    public static bool Known(string? status) => status is Pending or Confirmed or Rejected or Expired;
}

/// <summary>A rule an admin confirmed: this shop row is this variant. The importer uses it before it looks for candidates.</summary>
public sealed class FeedMatch
{
    public Guid Id { get; set; }
    public string SellerId { get; set; } = "";
    public string RowKey { get; set; } = "";
    public string VariantId { get; set; } = "";
    public string FeedBrand { get; set; } = "";
    public string FeedName { get; set; } = "";
    public int? SizeMl { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One price we saw for a shop's offer, kept only when the shop allowed it (<see cref="Seller.KeepHistory"/>). Holds a price and a time, nothing about a person.
/// The key is variant, seller and size (0 when the shop gives none), so the line continues when a shop relists the same item.
/// </summary>
public sealed class OfferPricePoint
{
    public long Id { get; set; }
    public string VariantId { get; set; } = "";
    public string SellerId { get; set; } = "";
    public int SizeMl { get; set; }
    public decimal Price { get; set; }
    public DateTimeOffset SeenAt { get; set; }

    /// <summary><c>feed</c>, <c>affiliate</c> or <c>admin</c>.</summary>
    public string Source { get; set; } = OfferRules.SourceFeed;

    /// <summary>An admin found it wrong; the display ignores it, the row stays as an audit trail.</summary>
    public bool Retracted { get; set; }
}
