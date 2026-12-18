using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public sealed record RawAccord(string Name, double? Strength);

/// <summary>A fragrance exactly as one source describes it, before normalisation. All text is already length-capped.</summary>
public sealed class RawFragrance
{
    public string Source { get; init; } = "";
    public string SourceId { get; init; } = "";
    public string? Url { get; init; }
    public string Name { get; init; } = "";
    public string House { get; init; } = "";
    public int? Year { get; init; }
    public string? Concentration { get; init; }
    public Gender? Gender { get; init; }
    public Category? Category { get; init; }
    public string? Family { get; init; }
    public IReadOnlyList<string> Perfumers { get; init; } = [];
    public IReadOnlyList<string> Top { get; init; } = [];
    public IReadOnlyList<string> Heart { get; init; } = [];
    public IReadOnlyList<string> Base { get; init; } = [];
    public IReadOnlyList<string> Untiered { get; init; } = [];
    public IReadOnlyList<RawAccord> Accords { get; init; } = [];
    public string? Description { get; init; }
}

/// <summary>One external data source. Read-only, rate limited, on demand only (docs/INTEGRATIONS.md).</summary>
public interface ISourceAdapter
{
    string Id { get; }

    Task<IReadOnlyList<RawFragrance>> SearchByNotesAsync(IReadOnlyList<string> noteNames, int limit, CancellationToken ct);
}

/// <summary>Persistence port of the catalog; implemented with EF Core in Infrastructure.</summary>
public interface ICatalogStore
{
    Task<List<Fragrance>> FindByNotesAsync(IReadOnlyCollection<string> noteIds, int limit, CancellationToken ct);

    Task<Dictionary<string, Fragrance>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct);

    Task<IReadOnlyList<string>> ListPublishedIdsAsync(int limit, CancellationToken ct);

    Task<Fragrance?> GetPublishedAsync(string id, CancellationToken ct);

    Task SaveAsync(IReadOnlyCollection<Fragrance> records, CancellationToken ct);

    Task<IReadOnlyList<string>?> CacheGetAsync(string key, DateTimeOffset now, CancellationToken ct);

    Task CacheSetAsync(string key, IReadOnlyList<string> ids, DateTimeOffset expiresAt, CancellationToken ct);
}

public sealed record CatalogItem(string Id, string Name, string Brand, string BrandSlug, int? Year, string? Family, string? Gender, bool Reviewed);

public sealed record CatalogPage(IReadOnlyList<CatalogItem> Items, int Page, int PageSize, int Total);

public sealed record BrandItem(string Slug, string Name, int Fragrances);

public sealed record CatalogQuery(string? Text, string? Brand, string? Family, Gender? Gender, string? NoteId, int Page);

/// <summary>Browsing and text search over our own catalog. Never calls an outside source and never touches a quota.</summary>
public interface ICatalogBrowse
{
    public const int PageSize = 24;
    public const int MaxPage = 200;

    Task<CatalogPage> SearchAsync(CatalogQuery query, CancellationToken ct);

    Task<IReadOnlyList<BrandItem>> BrandsAsync(CancellationToken ct);

    Task<BrandItem?> BrandAsync(string slug, CancellationToken ct);

    /// <summary>Reviewed (published) records only, for search engines. Drafts are searchable but not listed here.</summary>
    Task<SitemapData> SitemapAsync(int limit, CancellationToken ct);
}

public sealed record SitemapEntry(string Id, DateTimeOffset UpdatedAt);

public sealed record SitemapData(IReadOnlyList<SitemapEntry> Fragrances, IReadOnlyList<string> Brands);
