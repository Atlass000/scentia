using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Scentia.Catalog.Application;

namespace Scentia.Catalog.Infrastructure.Sources;

/// <summary>Settings of the nightly open-data sync. Off by default: <c>Catalog:SourceSync:Enabled</c>.</summary>
public sealed class SourceSyncOptions
{
    public bool Enabled { get; set; }

    /// <summary>Records one source may add to staging per night.</summary>
    public int MaxPerSource { get; set; } = 500;

    /// <summary>Pause between two requests to the same service.</summary>
    public int MinIntervalMs { get; set; } = 1000;

    /// <summary>Wikidata class whose items are perfumes. Check the id on wikidata.org before the first run.</summary>
    public string PerfumeClass { get; set; } = "Q131746";

    /// <summary>
    /// Ids of the sources the nightly job may ask (<c>Catalog:SourceSync:Sources</c>). Not set means Wikidata only; every other source,
    /// such as <c>obf</c> (Open Beauty Facts), stays off until it is listed here.
    /// </summary>
    public string[]? Sources { get; set; }

    public bool IsListed(string sourceId) => (Sources ?? [WikidataSource.SourceId]).Contains(sourceId, StringComparer.Ordinal);
}

/// <summary>Keeps requests to the open services slow and bounded: one at a time, a pause between them.</summary>
public sealed class OpenSourceGate(IOptions<SourceSyncOptions> options, TimeProvider clock)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _last = DateTimeOffset.MinValue;

    public async Task WaitTurnAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var wait = _last + TimeSpan.FromMilliseconds(Math.Max(options.Value.MinIntervalMs, 0)) - clock.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, ct);
            _last = clock.GetUtcNow();
        }
        finally
        {
            _lock.Release();
        }
    }
}

public static class OpenSourceHttp
{
    /// <summary>A descriptive agent as Wikimedia asks for. It names the project and its public repository, nothing about a person.</summary>
    public const string UserAgent = "ScentiaBot/1.0 (+https://github.com/Atlass000/scentia; open data catalog sync)";

    public const int MaxBytes = 8 * 1024 * 1024;

    public static void Configure(HttpClient client)
    {
        client.Timeout = TimeSpan.FromSeconds(45);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public static async Task<string> GetStringAsync(HttpClient client, Uri uri, OpenSourceGate gate, CancellationToken ct)
    {
        await gate.WaitTurnAsync(ct);
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("Answer too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes) throw new InvalidDataException("Answer too large.");
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}

public sealed record WikidataItem(string QId, string Name, string Brand, int? Year, string? ImageFile, DateTimeOffset? Modified);

/// <summary>Reads the JSON a Wikidata SPARQL query returns. Defensive: a row we cannot read is skipped, nothing is guessed. Pure; tested with fixtures only.</summary>
public static partial class WikidataParser
{
    public const int MaxRows = 2000;

    [GeneratedRegex(@"^Q\d{1,12}$")]
    private static partial Regex QidPattern();

    [GeneratedRegex(@"^https?://www\.wikidata\.org/entity/(Q\d{1,12})$")]
    private static partial Regex EntityPattern();

    [GeneratedRegex(@"^https?://commons\.wikimedia\.org/wiki/Special:FilePath/(.+)$")]
    private static partial Regex FilePathPattern();

    public static bool IsQid(string? value) => value is not null && QidPattern().IsMatch(value);

    public static IReadOnlyList<WikidataItem> Parse(string json)
    {
        var items = new List<WikidataItem>();
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return items;
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Object || !results.TryGetProperty("bindings", out var bindings) || bindings.ValueKind != JsonValueKind.Array)
                return items;
            var seen = new HashSet<string>();
            foreach (var row in bindings.EnumerateArray().Take(MaxRows))
            {
                if (row.ValueKind != JsonValueKind.Object) continue;
                var entity = Value(row, "item");
                var match = entity is null ? null : EntityPattern().Match(entity);
                if (match is null || !match.Success) continue;
                var qid = match.Groups[1].Value;
                var name = TextNormalizer.Clean(Value(row, "itemLabel"), CandidateRules.MaxName);
                var brand = TextNormalizer.Clean(Value(row, "brandLabel"), CandidateRules.MaxBrand);
                // The label service answers with the id itself when an item has no label in our languages.
                if (name is null || brand is null || QidPattern().IsMatch(name) || QidPattern().IsMatch(brand)) continue;
                if (!seen.Add(qid)) continue; // an item with several images or dates: first row wins
                items.Add(new WikidataItem(qid, name, brand, YearOf(Value(row, "inception")), ImageFileOf(Value(row, "image")), DateOf(Value(row, "modified"))));
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return items;
    }

    private static string? Value(JsonElement row, string name) =>
        row.TryGetProperty(name, out var cell) && cell.ValueKind == JsonValueKind.Object && cell.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? YearOf(string? iso) =>
        iso is { Length: >= 4 } && int.TryParse(iso.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y is >= 1000 and <= 2100 ? y : null;

    private static DateTimeOffset? DateOf(string? iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    private static string? ImageFileOf(string? url)
    {
        var m = url is null ? null : FilePathPattern().Match(url);
        if (m is null || !m.Success) return null;
        var file = Uri.UnescapeDataString(m.Groups[1].Value).Replace('_', ' ').Trim();
        return file.Length is > 0 and <= 240 && !file.Contains('|') && !file.Contains('/') && !file.Any(char.IsControl) ? file : null;
    }
}

public sealed record CommonsFile(string Title, string Url, string PageUrl, string? Licence, string? Author);

/// <summary>Reads Wikimedia Commons <c>imageinfo</c> answers. Pure; tested with fixtures only.</summary>
public static partial class CommonsParser
{
    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    /// <summary>Files by normalised title (<c>File:Name.jpg</c>, underscores as spaces). Only files with a licence name are returned with it set.</summary>
    public static IReadOnlyDictionary<string, CommonsFile> Parse(string json)
    {
        var files = new Dictionary<string, CommonsFile>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return files;
            if (!doc.RootElement.TryGetProperty("query", out var query) || query.ValueKind != JsonValueKind.Object || !query.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Object) return files;
            foreach (var page in pages.EnumerateObject().Take(100))
            {
                var p = page.Value;
                if (p.ValueKind != JsonValueKind.Object || p.TryGetProperty("missing", out _)) continue;
                var title = p.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (title is null || !p.TryGetProperty("imageinfo", out var info) || info.ValueKind != JsonValueKind.Array || info.GetArrayLength() == 0) continue;
                var first = info[0];
                if (first.ValueKind != JsonValueKind.Object) continue;
                // Prefer the scaled copy: bottle photos on Commons can be many megabytes.
                var url = Str(first, "thumburl") ?? Str(first, "url");
                var pageUrl = Str(first, "descriptionurl");
                if (url is null || pageUrl is null) continue;
                string? licence = null, author = null;
                if (first.TryGetProperty("extmetadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
                {
                    licence = MetaValue(meta, "LicenseShortName");
                    author = TextNormalizer.Clean(WebUtility.HtmlDecode(Tags().Replace(MetaValue(meta, "Artist") ?? "", "")), CandidateRules.MaxAuthor);
                }

                files[title.Replace('_', ' ')] = new CommonsFile(title, url, pageUrl, licence, author);
            }
        }
        catch (JsonException)
        {
            return new Dictionary<string, CommonsFile>();
        }

        return files;
    }

    private static string? Str(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? MetaValue(JsonElement meta, string name) =>
        meta.TryGetProperty(name, out var m) && m.ValueKind == JsonValueKind.Object ? Str(m, "value") : null;
}

/// <summary>Asks Wikimedia Commons for licence, author and address of files. One request per 20 files, paced by <see cref="OpenSourceGate"/>.</summary>
public sealed class CommonsClient(HttpClient http, OpenSourceGate gate)
{
    public const int BatchSize = 20;
    public static readonly Uri Api = new("https://commons.wikimedia.org/w/api.php");

    public static Uri RequestFor(IEnumerable<string> fileNames)
    {
        var titles = string.Join('|', fileNames.Select(n => "File:" + n));
        return new Uri(Api, "?action=query&format=json&prop=imageinfo&iiprop=url%7Cextmetadata&iiurlwidth=800"
            + "&iiextmetadatafilter=LicenseShortName%7CArtist&titles=" + Uri.EscapeDataString(titles));
    }

    public async Task<IReadOnlyDictionary<string, CommonsFile>> GetFilesAsync(IReadOnlyList<string> fileNames, CancellationToken ct)
    {
        var all = new Dictionary<string, CommonsFile>(StringComparer.Ordinal);
        foreach (var batch in fileNames.Chunk(BatchSize))
        {
            var json = await OpenSourceHttp.GetStringAsync(http, RequestFor(batch), gate, ct);
            foreach (var (title, file) in CommonsParser.Parse(json)) all[title] = file;
        }

        return all;
    }
}

/// <summary>
/// Wikidata perfumes (CC0) with their Commons photo when the photo has an allowed licence. Items need a label and a brand; nothing else is guessed.
/// Lists items changed since the cursor, oldest first, so a long backlog is worked off over several nights.
/// </summary>
public sealed class WikidataSource(HttpClient http, CommonsClient commons, OpenSourceGate gate, IOptions<SourceSyncOptions> options, TimeProvider clock) : ICatalogSource
{
    public const string SourceId = "wikidata";
    public static readonly Uri Endpoint = new("https://query.wikidata.org/sparql");

    public string Id => SourceId;

    public static string QueryFor(string perfumeClass, DateTimeOffset? since, int limit)
    {
        if (!WikidataParser.IsQid(perfumeClass)) throw new ArgumentException("Not a Wikidata class id.", nameof(perfumeClass));
        var filter = since is { } s ? $"FILTER(?modified >= \"{s.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}\"^^xsd:dateTime)" : "";
        return $$"""
            SELECT ?item ?itemLabel ?brandLabel ?inception ?image ?modified WHERE {
              ?item wdt:P31/wdt:P279* wd:{{perfumeClass}} .
              ?item wdt:P176|wdt:P1716 ?brand .
              ?item schema:dateModified ?modified .
              OPTIONAL { ?item wdt:P571|wdt:P577 ?inception . }
              OPTIONAL { ?item wdt:P18 ?image . }
              {{filter}}
              SERVICE wikibase:label { bd:serviceParam wikibase:language "en,tr". }
            } ORDER BY ?modified LIMIT {{Math.Clamp(limit, 1, 1000)}}
            """;
    }

    public async Task<CandidateBatch> FetchChangedSinceAsync(DateTimeOffset? since, int limit, CancellationToken ct)
    {
        var started = clock.GetUtcNow();
        var query = QueryFor(options.Value.PerfumeClass, since, limit);
        var uri = new Uri(Endpoint, "?format=json&query=" + Uri.EscapeDataString(query));
        var items = WikidataParser.Parse(await OpenSourceHttp.GetStringAsync(http, uri, gate, ct));

        var files = await commons.GetFilesAsync(items.Where(i => i.ImageFile is not null).Select(i => i.ImageFile!).Distinct().ToList(), ct);
        var records = new List<CandidateRecord>();
        foreach (var item in items)
        {
            CandidatePhoto? photo = null;
            if (item.ImageFile is { } name && (files.TryGetValue("File:" + name, out var file) || files.TryGetValue("File:" + char.ToUpperInvariant(name[0]) + name[1..], out file)) && LicenceRules.IsAllowed(file.Licence))
                photo = new CandidatePhoto(file.Url, file.Licence!, file.Author, file.PageUrl);
            records.Add(new CandidateRecord(
                item.Name, item.Brand, item.Year, SourceId, item.QId, LicenceRules.Cc0, "Wikidata contributors", started, photo, "https://www.wikidata.org/wiki/" + item.QId));
        }

        // A full page means more is waiting: continue from the newest change we saw. A short page means we caught up.
        var cursor = items.Count >= Math.Clamp(limit, 1, 1000) ? items.Max(i => i.Modified) : started;
        return new CandidateBatch(records, cursor);
    }
}
