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
