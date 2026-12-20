using System.Text.RegularExpressions;

namespace Scentia.Catalog.Domain;

/// <summary>
/// F7 rules for prices (docs/superpowers/specs/2026-12-19-f7-sellers-prices-design.md). Pure functions, so tests can use a fake clock.
/// A price under 24 hours old is shown normally, under 72 hours with a warning, older ones are hidden. Stale is never shown as current.
/// </summary>
public static partial class OfferRules
{
    public const string SourceAdmin = "admin";
    public const string SourceFeed = "feed";
    public const string SourceAffiliate = "affiliate";
    public const string SellerActive = "active";
    public const string SellerPaused = "paused";

    public const string Fresh = "fresh";
    public const string Stale = "stale";
    public const string Hidden = "hidden";

    public const int FreshHours = 24;
    public const int StaleHours = 72;
    public const decimal MinPrice = 50m;
    public const decimal MaxPrice = 100_000m;
    public const string Currency = "TRY";

    public static string Freshness(DateTimeOffset checkedAt, DateTimeOffset now)
    {
        var age = now - checkedAt;
        if (age < TimeSpan.Zero) return Fresh; // a clock a little ahead is not a reason to hide a price
        return age < TimeSpan.FromHours(FreshHours) ? Fresh : age < TimeSpan.FromHours(StaleHours) ? Stale : Hidden;
    }

    public static bool ValidPrice(decimal? price) => price is { } p && p is >= MinPrice and <= MaxPrice;

    public static bool ValidSize(int? ml) => ml is null or (> 0 and <= 5000);

    public static bool ValidSource(string? source) => source is SourceAdmin or SourceFeed or SourceAffiliate;

    /// <summary>https, absolute, no user info, and on the seller's own site (or a sub-domain of it).</summary>
    public static bool LinkOnSellerSite(string? link, string? siteUrl)
    {
        if (string.IsNullOrWhiteSpace(link) || link.Length > 500) return false;
        if (!Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo)) return false;
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps) return false;
        var host = u.IdnHost.ToLowerInvariant();
        var own = site.IdnHost.ToLowerInvariant();
        if (own.StartsWith("www.", StringComparison.Ordinal)) own = own[4..];
        return host == own || host == "www." + own || host.EndsWith("." + own, StringComparison.Ordinal);
    }

    public static bool ValidSiteUrl(string? siteUrl) =>
        siteUrl is { Length: <= 200 } && Uri.TryCreate(siteUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(u.UserInfo) && u.Host.Contains('.');

    public static bool ValidName(string? name) => name is { Length: >= 2 and <= 100 } && name.All(c => !char.IsControl(c) && c is not ('<' or '>'));

    public static string Slug(string name) => SlugCleaner().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugCleaner();
}

/// <summary>A price feed a shop allowed us to read (docs/INTEGRATIONS.md lists it before it is used). Set up by an admin only.</summary>
public sealed class Feed
{
    public string Id { get; set; } = "";
    public string SellerId { get; set; } = "";

    /// <summary>https, on the seller's own site, no redirects followed.</summary>
    public string Url { get; set; } = "";

    public bool Enabled { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public string? LastStatus { get; set; }
}

/// <summary>The log of one feed run: counts only, never feed content.</summary>
public sealed class FeedRun
{
    public Guid Id { get; set; }
    public string FeedId { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string Status { get; set; } = "";
    public int Rows { get; set; }
    public int Updated { get; set; }
    public int Unmatched { get; set; }
    public int Rejected { get; set; }
    public int Held { get; set; }
    public int Removed { get; set; }

    /// <summary>Rows linked by exact brand and name (or by a rule an admin confirmed), and rows put in the review queue.</summary>
    public int MatchedByName { get; set; }
    public int Queued { get; set; }
}

/// <summary>One line of a feed. Matched by variant id, GTIN, or exact brand and name; close names go to a human, they are never linked by guess.</summary>
public sealed record FeedRow(string? VariantId, string? Gtin, decimal? Price, int? SizeMl, string? Url, bool? InStock, string? Brand = null, string? Name = null);
