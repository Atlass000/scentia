namespace Scentia.Catalog.Domain;

/// <summary>Review state of a v2 record. Only <see cref="Published"/> is returned by public endpoints.</summary>
public enum RecordStatus { Draft, InReview, Published, Hidden }

/// <summary>A fragrance house.</summary>
public sealed class Brand
{
    /// <summary>The house slug, same as <c>Fragrance.HouseSlug</c> in v1.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Country { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Draft;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>An optional line inside a brand.</summary>
public sealed class Series
{
    public string Id { get; set; } = "";
    public string BrandId { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>The scent itself, independent of bottle. Flankers and limited editions are <see cref="Variant"/>s of it.</summary>
public sealed class FragranceV2
{
    /// <summary>Same value as the v1 id (<c>house-slug--name-slug</c>), so favorites and links keep working.</summary>
    public string Id { get; set; } = "";
    public string BrandId { get; set; } = "";
    public string? SeriesId { get; set; }
    public string Name { get; set; } = "";
    public int? Year { get; set; }
    public string? Family { get; set; }
    public Gender? Gender { get; set; }
    public Category? Category { get; set; }
    public string? Description { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Draft;
    /// <summary>Normalised <c>brand name</c> text that catalog search matches against (see TextNormalizer).</summary>
    public string SearchKey { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<Variant> Variants { get; set; } = [];
}

/// <summary>A concentration or edition of a fragrance.</summary>
public sealed class Variant
{
    public string Id { get; set; } = "";
    public string FragranceId { get; set; } = "";
    public string? Concentration { get; set; }
    public string? Edition { get; set; }
    public int? LaunchYear { get; set; }
    public string? Gtin { get; set; }
}

/// <summary>A seller's listing for a variant. Created empty in F2; filled from permitted feeds in F7.</summary>
public sealed class Offer
{
    public string Id { get; set; } = "";
    public string VariantId { get; set; } = "";
    public string Seller { get; set; } = "";
    public string Url { get; set; } = "";
    public decimal? Price { get; set; }
    public string? Currency { get; set; }
    public DateTimeOffset CheckedAt { get; set; }

    /// <summary>F7: the seller row this offer belongs to (<see cref="Seller"/> keeps the display name).</summary>
    public string? SellerId { get; set; }

    public int? SizeMl { get; set; }

    /// <summary><c>admin</c> (typed by an admin), later <c>feed</c> and <c>affiliate</c>.</summary>
    public string Source { get; set; } = OfferRules.SourceAdmin;

    /// <summary>Null when the source does not say.</summary>
    public bool? InStock { get; set; }

    /// <summary>The link earns Scentia money; the page says so and the link carries rel="sponsored".</summary>
    public bool Sponsored { get; set; }
}

/// <summary>A shop whose prices may be shown. Created and paused by admins only.</summary>
public sealed class Seller
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SiteUrl { get; set; } = "";
    public string Country { get; set; } = "TR";
    public string SourceType { get; set; } = OfferRules.SourceAdmin;
    public string Status { get; set; } = OfferRules.SellerActive;
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>F7: the shop said in writing that we may keep and show its past prices. Off until an admin switches it on; off means no price points are stored for the shop.</summary>
    public bool KeepHistory { get; set; }
}

/// <summary>Where one field value came from. No row means the value has no source and the data-quality report flags it.</summary>
public sealed class Provenance
{
    public long Id { get; set; }
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Field { get; set; } = "";
    public string Source { get; set; } = "";
    public string? SourceId { get; set; }
    public string? Url { get; set; }
    public string License { get; set; } = "";
    public DateTimeOffset FetchedAt { get; set; }
    public double? Confidence { get; set; }
}

/// <summary>A merged duplicate: its old id still resolves, to the record it was folded into.</summary>
public sealed class FragranceAlias
{
    public string FromId { get; set; } = "";
    public string IntoId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
