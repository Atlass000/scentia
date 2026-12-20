using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Scentia.Catalog.Application;

namespace Scentia.Catalog.Infrastructure.Sources;

public sealed record ObfProduct(string Code, string Name, string Brand, string? PhotoUrl, string? Uploader, DateTimeOffset? Modified);

/// <summary>Reads the JSON of an Open Beauty Facts product search. Defensive: a product we cannot read is skipped, nothing is guessed. Pure; tested with fixtures only.</summary>
public static partial class ObfParser
{
    public const int MaxProducts = 1000;

    [GeneratedRegex(@"^\d{8,14}$")]
    private static partial Regex Barcode();

    [GeneratedRegex(@"^https://(?:images|static)\.openbeautyfacts\.org/[A-Za-z0-9._~/%-]{1,300}$")]
    private static partial Regex ImageHost();

    public static IReadOnlyList<ObfProduct> Parse(string json)
    {
        var products = new List<ObfProduct>();
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("products", out var list) || list.ValueKind != JsonValueKind.Array) return products;
            var seen = new HashSet<string>();
            foreach (var p in list.EnumerateArray().Take(MaxProducts))
            {
                if (p.ValueKind != JsonValueKind.Object) continue;
                var code = Str(p, "code");
                if (code is null || !Barcode().IsMatch(code) || !seen.Add(code)) continue;
                var name = TextNormalizer.Clean(PerfumeNameCleaner.Clean(TextNormalizer.Clean(Str(p, "product_name"), CandidateRules.MaxName)), CandidateRules.MaxName);
                // "brands" is a comma separated list; the first one is the maker.
                var brand = TextNormalizer.Clean(Str(p, "brands")?.Split(',')[0], CandidateRules.MaxBrand);
                if (name is null || brand is null) continue;
                var photo = Str(p, "image_front_url");
                if (photo is null || !ImageHost().IsMatch(photo)) photo = null;
                products.Add(new ObfProduct(code, name, brand, photo, photo is null ? null : UploaderOf(p), TimeOf(p)));
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return products;
    }

    /// <summary>The user who uploaded the front image: <c>images.front_xx.imgid</c> points to <c>images.&lt;imgid&gt;.uploader</c>.</summary>
    private static string? UploaderOf(JsonElement product)
    {
        if (!product.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Object) return null;
        foreach (var entry in images.EnumerateObject())
        {
            if (!entry.Name.StartsWith("front", StringComparison.Ordinal) || entry.Value.ValueKind != JsonValueKind.Object) continue;
            var id = entry.Value.TryGetProperty("imgid", out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null) : null;
            if (id is null || !images.TryGetProperty(id, out var raw) || raw.ValueKind != JsonValueKind.Object) continue;
            var uploader = TextNormalizer.Clean(Str(raw, "uploader"), 100);
            if (uploader is not null) return uploader;
        }

        return null;
    }

    private static DateTimeOffset? TimeOf(JsonElement p) =>
        p.TryGetProperty("last_modified_t", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var t) && t is > 0 and < 4_102_444_800 ? DateTimeOffset.FromUnixTimeSeconds(t) : null;

    private static string? Str(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>
/// Open Beauty Facts perfumes (data under ODbL, images under CC BY-SA). Asks for the perfume category, changed since the cursor, oldest first
/// worked off over several nights. One request per run at 1 per second, no redirects, 8 MB and 45 s limits. Off unless listed in
/// <c>Catalog:SourceSync:Sources</c>. A product has no year and no notes; none are invented.
/// </summary>
public sealed class OpenBeautyFactsSource(HttpClient http, OpenSourceGate gate, TimeProvider clock) : ICatalogSource
{
    public const string SourceId = "obf";
    public static readonly Uri Endpoint = new("https://world.openbeautyfacts.org/api/v2/search");

    public string Id => SourceId;

    public static Uri RequestFor(DateTimeOffset? since, int limit)
    {
        var size = Math.Clamp(limit, 1, ObfParser.MaxProducts);
        var query = "?categories_tags_en=perfumes&sort_by=last_modified_t&page_size=" + size.ToString(CultureInfo.InvariantCulture)
            + "&fields=code%2Cproduct_name%2Cbrands%2Cimage_front_url%2Cimages%2Clast_modified_t";
        if (since is { } s) query += "&last_modified_t=%3E" + s.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return new Uri(Endpoint, query);
    }

    public async Task<CandidateBatch> FetchChangedSinceAsync(DateTimeOffset? since, int limit, CancellationToken ct)
    {
        var started = clock.GetUtcNow();
        var products = ObfParser.Parse(await OpenSourceHttp.GetStringAsync(http, RequestFor(since, limit), gate, ct))
            .Where(p => since is null || p.Modified is null || p.Modified >= since)
            .OrderBy(p => p.Modified ?? DateTimeOffset.MinValue).ToList();

        var records = products.Select(p => new CandidateRecord(
            p.Name, p.Brand, null, SourceId, p.Code, LicenceRules.Odbl, "Open Beauty Facts contributors", started,
            p.PhotoUrl is null ? null : new CandidatePhoto(p.PhotoUrl, LicenceRules.CcBySa, p.Uploader is null ? null : "Open Beauty Facts contributor " + p.Uploader, "https://world.openbeautyfacts.org/product/" + p.Code),
            "https://world.openbeautyfacts.org/product/" + p.Code)).ToList();

        // A full page means more may be waiting: continue from the newest change we saw (equal ones come again and are deduplicated). A short page means we caught up.
        var cursor = products.Count >= Math.Clamp(limit, 1, ObfParser.MaxProducts) ? products.Max(p => p.Modified) : started;
        return new CandidateBatch(records, cursor);
    }
}
