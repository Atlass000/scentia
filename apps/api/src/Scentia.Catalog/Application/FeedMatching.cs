using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

/// <summary>One option for a human to confirm: a variant, how close it looks (0 to 1) and why. Reasons are fixed codes, the web app words them.</summary>
public sealed record MatchOption(string VariantId, double Confidence, IReadOnlyList<string> Reasons);

/// <summary>A variant as the matcher sees it: brand and name text plus the label forms a shop may use.</summary>
public sealed record MatchTarget(string VariantId, string FragranceId, string BrandKey, string NameKey, string NameConcentrationKey, string FullKey,
    HashSet<string> Tokens, string? ConcentrationKey, bool OnlyVariant);

/// <summary>
/// F7 matching beyond GTIN (docs/superpowers/specs/2026-12-20-f7-price-history-and-matching-design.md). Pure functions. Exact normalised brand and name
/// may link a row by itself; anything close goes to a human. A different brand never matches. Nothing here calls a network or a model.
/// </summary>
public static class FeedMatching
{
    public const double QueueThreshold = 0.6;
    public const int MaxOptions = 3;
    public const int PendingCap = 2000;
    public const int ExpireAfterDays = 30;
    public const int DeleteExpiredAfterDays = 90;

    private static readonly Dictionary<string, string> Abbreviations = new()
    {
        ["edp"] = "eau de parfum", ["edt"] = "eau de toilette", ["edc"] = "eau de cologne", ["edparfum"] = "eau de parfum",
    };

    private static readonly string[] Concentrations = ["eau de parfum", "eau de toilette", "eau de cologne", "extrait de parfum", "extrait", "parfum", "cologne"];

    /// <summary>Normal form of a brand or name: folded, lower case, shop abbreviations spelled out.</summary>
    public static string Key(string? text)
    {
        var normal = TextNormalizer.Normalize(text);
        if (normal.Length == 0) return "";
        return string.Join(' ', normal.Split(' ').Select(t => Abbreviations.GetValueOrDefault(t, t)));
    }

    /// <summary>Text a shop sends: 2 to 100 characters, no control characters, no angle brackets. Anything else is not used.</summary>
    public static string? CleanText(string? text)
    {
        var cleaned = TextNormalizer.Clean(text, 101);
        return cleaned is { Length: >= 2 and <= 100 } && cleaned.All(c => c is not ('<' or '>')) ? cleaned : null;
    }

    public static string RowKey(string sellerId, string brandKey, string nameKey, int? sizeMl)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{sellerId}\n{brandKey}\n{nameKey}\n{sizeMl}"));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    public static MatchTarget Target(string variantId, string fragranceId, string brandName, string fragranceName, string? concentration, string? edition, int variantsOfFragrance)
    {
        var name = Key(fragranceName);
        var conc = Key(concentration);
        var edit = Key(edition);
        var nameConc = string.Join(' ', new[] { name, conc }.Where(x => x.Length > 0));
        var full = string.Join(' ', new[] { name, conc, edit }.Where(x => x.Length > 0));
        return new MatchTarget(variantId, fragranceId, Key(brandName), name, nameConc, full, Tokens(full), conc.Length == 0 ? null : conc, variantsOfFragrance == 1);
    }

    private static HashSet<string> Tokens(string key) => key.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

    /// <summary>The row's name with the brand taken off the front when the shop repeats it ("Dior Sauvage" under brand Dior).</summary>
    public static string NameWithoutBrand(string brandKey, string nameKey) =>
        brandKey.Length > 0 && nameKey.StartsWith(brandKey + " ", StringComparison.Ordinal) ? nameKey[(brandKey.Length + 1)..] : nameKey;

    /// <summary>The one variant whose brand, name and concentration equal the row's, or null when none or several do.</summary>
    public static (string? VariantId, bool Ambiguous) Exact(string brandKey, string nameKey, IEnumerable<MatchTarget> sameBrand)
    {
        var hits = sameBrand.Where(t => t.BrandKey == brandKey && (t.FullKey == nameKey || t.NameConcentrationKey == nameKey || (t.OnlyVariant && t.NameKey == nameKey)))
            .Select(t => t.VariantId).Distinct().ToList();
        return hits.Count == 1 ? (hits[0], false) : (null, hits.Count > 1);
    }

    /// <summary>Up to three variants of the same brand that look close (name words overlap from 0.6). Never links; only suggests.</summary>
    public static IReadOnlyList<MatchOption> Candidates(string brandKey, string nameKey, IEnumerable<MatchTarget> sameBrand)
    {
        var rowTokens = Tokens(nameKey);
        if (rowTokens.Count == 0) return [];
        var rowConcentration = Concentrations.FirstOrDefault(c => nameKey.Contains(c, StringComparison.Ordinal));
        var found = new List<MatchOption>();
        foreach (var t in sameBrand.Where(t => t.BrandKey == brandKey))
        {
            var shared = rowTokens.Count(x => t.Tokens.Contains(x));
            var score = 2.0 * shared / (rowTokens.Count + t.Tokens.Count);
            var sameName = t.NameKey == nameKey || nameKey.StartsWith(t.NameKey + " ", StringComparison.Ordinal);
            if (sameName) score = Math.Max(score, 0.7);
            if (score < QueueThreshold) continue;
            var reasons = new List<string> { "same_brand" };
            reasons.Add(sameName ? "same_name" : "name_close");
            if (rowConcentration is not null && t.ConcentrationKey is not null && !t.ConcentrationKey.Contains(rowConcentration, StringComparison.Ordinal)) reasons.Add("concentration_differs");
            found.Add(new MatchOption(t.VariantId, Math.Round(score, 2), reasons));
        }

        return found.OrderByDescending(o => o.Confidence).ThenBy(o => o.VariantId, StringComparer.Ordinal).Take(MaxOptions).ToList();
    }

    public static string ToJson(IReadOnlyList<MatchOption> options) => JsonSerializer.Serialize(options);

    public static IReadOnlyList<MatchOption> FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<List<MatchOption>>(json) ?? []; }
        catch (JsonException) { return []; }
    }
}
