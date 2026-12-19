using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Community.Application;

public static class RankingKinds
{
    public const string Top = "top";
    public const string Saved = "saved";
    public const string Rising = "rising";

    /// <summary>A fragrance enters a list only with this many (weighted) raters, savers or events.</summary>
    public const int MinEntries = 10;

    /// <summary>k-anonymity: a count below this is never shown as a number.</summary>
    public const int MinPeople = 5;

    public const int PageSize = 20;
    public const int MaxCandidates = 500;

    public static bool Valid(string? kind) => kind is Top or Saved or Rising;
}

public sealed record RankingItem(int Rank, string FragranceId, string Name, string House, double? Score, string Confidence, int? Raters, int? Savers, string? Trend);

public sealed record BrandOption(string Slug, string Name);

/// <summary>FamilyOptions and BrandOptions list only what the unfiltered list contains, so a filter never leads to an empty page by design.</summary>
public sealed record RankingPage(string Kind, int Page, int PageSize, int Total, bool EnoughData, DateTimeOffset? UpdatedAt, IReadOnlyList<RankingItem> Items,
    IReadOnlyList<string> FamilyOptions, IReadOnlyList<BrandOption> BrandOptions);

/// <summary>Reads the nightly score table; never computes on the request. Only aggregates leave this class.</summary>
public sealed class RankingService(ICommunityStore store, IFragranceLookup catalog)
{
    public async Task<RankingPage> GetAsync(string kind, string? family, string? brand, int page, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 50);
        var rows = await store.ListScoresAsync(kind, RankingKinds.MaxCandidates, ct);
        var summaries = await catalog.GetSummariesAsync(rows.Select(r => r.FragranceId).ToList(), ct);

        var matching = rows.Where(r => summaries.TryGetValue(r.FragranceId, out var s)
            && (family is null || string.Equals(s.Family, family, StringComparison.OrdinalIgnoreCase))
            && (brand is null || string.Equals(s.HouseSlug, brand, StringComparison.OrdinalIgnoreCase))).ToList();

        var familyOptions = summaries.Values.Select(v => v.Family).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(40).ToList();
        var brandOptions = summaries.Values.Where(v => !string.IsNullOrWhiteSpace(v.HouseSlug)).GroupBy(v => v.HouseSlug!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BrandOption(g.Key, g.First().House)).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Take(100).ToList();

        var items = matching.Skip((page - 1) * RankingKinds.PageSize).Take(RankingKinds.PageSize)
            .Select((r, i) =>
            {
                var s = summaries[r.FragranceId];
                return new RankingItem((page - 1) * RankingKinds.PageSize + i + 1, r.FragranceId, s.Name, s.House,
                    r.Score is { } v ? Math.Round(v, 2) : null, r.Confidence,
                    r.Raters >= RankingKinds.MinPeople ? r.Raters : null,
                    r.Savers30d >= RankingKinds.MinPeople ? r.Savers30d : null,
                    kind == RankingKinds.Rising ? "up" : null);
            }).ToList();

        return new RankingPage(kind, page, RankingKinds.PageSize, matching.Count, matching.Count > 0,
            rows.Count > 0 ? rows.Max(r => r.UpdatedAt) : null, items, familyOptions, brandOptions);
    }
}
