using System.Text.Json;
using System.Text.RegularExpressions;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure.Sources;

/// <summary>
/// Defensive reading of source answers whose exact shape we do not control (ASVS V12/V13: external data is untrusted).
/// Anything we cannot read with confidence is skipped: a missing field stays missing, it is never guessed. Every text
/// is length-capped and stripped of control characters; links are kept only when https and on an allowed host.
/// </summary>
public sealed partial class SourceExtractor(string source, IReadOnlyCollection<string> allowedHosts)
{
    public const int MaxName = 200, MaxHouse = 100, MaxNote = 60, MaxNotesPerTier = 40, MaxDescription = 2000,
        MaxAccords = 30, MaxPerfumers = 10, MaxResults = 100, MaxNodes = 20_000, MaxDepth = 6;

    [GeneratedRegex(@"^[A-Za-z0-9._~-]{1,100}$")]
    private static partial Regex SafeId();

    [GeneratedRegex("unisex|shared|both", RegexOptions.IgnoreCase)]
    private static partial Regex UnisexRx();

    [GeneratedRegex(@"women|female|feminine|\bher\b", RegexOptions.IgnoreCase)]
    private static partial Regex FeminineRx();

    [GeneratedRegex(@"\bmen\b|\bmale\b|masculine|\bhim\b", RegexOptions.IgnoreCase)]
    private static partial Regex MasculineRx();

    [GeneratedRegex("parfum|toilette|cologne|extrait|edp|edt|perfume|oil", RegexOptions.IgnoreCase)]
    private static partial Regex ConcentrationRx();

    public static string? Slug(string? url)
    {
        if (url is null) return null;
        var path = url.Split('?', '#')[0].TrimEnd('/');
        var last = path[(path.LastIndexOf('/') + 1)..];
        return last.Length > 0 ? last : null;
    }

    private static string? Str(JsonElement e) =>
        e.ValueKind == JsonValueKind.String ? e.GetString() : null;

    private static JsonElement? First(JsonElement o, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (o.TryGetProperty(k, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)) return v;
        }

        return null;
    }

    private static string? NameOf(JsonElement? v, int max)
    {
        if (v is not { } e) return null;
        if (e.ValueKind == JsonValueKind.String) return TextNormalizer.Clean(e.GetString(), max);
        if (e.ValueKind == JsonValueKind.Object)
        {
            var inner = First(e, "name", "title", "label");
            return inner is { ValueKind: JsonValueKind.String } s ? TextNormalizer.Clean(s.GetString(), max) : null;
        }

        return null;
    }

    private static List<string> NoteList(JsonElement? v, int maxEach, int maxCount)
    {
        var result = new List<string>();
        if (v is not { } e) return result;
        if (e.ValueKind == JsonValueKind.String)
        {
            foreach (var part in e.GetString()!.Split(',', ';'))
            {
                if (TextNormalizer.Clean(part, maxEach) is { } c && result.Count < maxCount) result.Add(c);
            }
        }
        else if (e.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in e.EnumerateArray())
            {
                if (result.Count >= maxCount) break;
                if (NameOf(item, maxEach) is { } n) result.Add(n);
            }
        }

        return result;
    }

    private string? SafeUrl(string? url)
    {
        if (url is null || url.Length > 500) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        var host = uri.IdnHost.ToLowerInvariant();
        return allowedHosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)) ? uri.GetLeftPart(UriPartial.Path) : null;
    }

    /// <summary>Reads one fragrance, or null when name or house is missing.</summary>
    public RawFragrance? Extract(JsonElement o, string? fallbackUrl = null, string? fallbackId = null)
    {
        if (o.ValueKind != JsonValueKind.Object) return null;
        var name = NameOf(First(o, "name", "perfume", "title", "fragrance"), MaxName);
        var house = NameOf(First(o, "house", "brand", "maker", "designer", "house_name", "brand_name"), MaxHouse);
        if (name is null || house is null) return null;

        var url = SafeUrl(Str(First(o, "url", "link", "page", "scento_url", "href") ?? default)) ?? SafeUrl(fallbackUrl);
        var rawId = First(o, "slug", "id", "key") is { } idEl
            ? (idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.ValueKind == JsonValueKind.Number ? idEl.GetRawText() : null)
            : null;
        var sourceId = rawId is not null && SafeId().IsMatch(rawId) ? rawId : null;
        sourceId ??= fallbackId is not null && SafeId().IsMatch(fallbackId) ? fallbackId : null;
        sourceId ??= Slug(url) is { } s && SafeId().IsMatch(s) ? s : null;
        if (sourceId is null) return null;

        var container = First(o, "pyramid", "notes", "note_pyramid", "notePyramid", "composition");
        var p = container is { ValueKind: JsonValueKind.Object } obj ? obj : o;
        var top = NoteList(First(p, "top", "top_notes", "topNotes", "head"), MaxNote, MaxNotesPerTier);
        var heart = NoteList(First(p, "heart", "middle", "heart_notes", "heartNotes", "middle_notes", "middleNotes"), MaxNote, MaxNotesPerTier);
        var @base = NoteList(First(p, "base", "base_notes", "baseNotes", "drydown"), MaxNote, MaxNotesPerTier);
        var untiered = container switch
        {
            { ValueKind: JsonValueKind.Array or JsonValueKind.String } => NoteList(container, MaxNote, MaxNotesPerTier),
            { ValueKind: JsonValueKind.Object } c => NoteList(First(c, "all", "general", "untiered", "other"), MaxNote, MaxNotesPerTier),
            _ => NoteList(First(o, "general_notes", "generalNotes", "all_notes", "allNotes"), MaxNote, MaxNotesPerTier),
        };

        var accords = new List<RawAccord>();
        if (First(o, "accords", "main_accords", "mainAccords") is { ValueKind: JsonValueKind.Array } ar)
        {
            foreach (var a in ar.EnumerateArray())
            {
                if (accords.Count >= MaxAccords) break;
                if (NameOf(a, MaxNote) is not { } an) continue;
                double? strength = null;
                if (a.ValueKind == JsonValueKind.Object && First(a, "strength", "weight", "percentage", "score") is { ValueKind: JsonValueKind.Number } sv
                    && sv.TryGetDouble(out var d) && double.IsFinite(d))
                {
                    strength = d;
                }

                accords.Add(new RawAccord(an, strength));
            }
        }

        var perfumersEl = First(o, "perfumers", "perfumer", "noses", "nose");
        var perfumers = NoteList(perfumersEl, 100, MaxPerfumers);

        int? year = null;
        if (First(o, "year", "release_year", "releaseYear", "launched") is { } y)
        {
            var parsed = y.ValueKind == JsonValueKind.Number && y.TryGetInt32(out var yi) ? yi
                : y.ValueKind == JsonValueKind.String && int.TryParse(y.GetString(), out var ys) ? ys : 0;
            if (parsed is >= 1700 and <= 2100) year = parsed;
        }

        string? concentration = null;
        if (NameOf(First(o, "concentration", "oil_type", "oilType", "type"), 60) is { } conc && ConcentrationRx().IsMatch(conc)) concentration = conc;

        Gender? gender = null;
        if (Str(First(o, "gender", "audience", "for") ?? default) is { } g)
        {
            gender = UnisexRx().IsMatch(g) ? Gender.Unisex
                : FeminineRx().IsMatch(g) ? Gender.Feminine
                : MasculineRx().IsMatch(g) ? Gender.Masculine : null;
        }

        var family = NameOf(First(o, "family", "scent_family", "scentFamily", "olfactive_family"), 60);
        var description = TextNormalizer.Clean(Str(First(o, "description", "portrait", "summary") ?? default), MaxDescription);

        return new RawFragrance
        {
            Source = source, SourceId = sourceId, Url = url, Name = name, House = house, Year = year,
            Concentration = concentration, Gender = gender, Family = family, Perfumers = perfumers,
            Top = top, Heart = heart, Base = @base, Untiered = untiered, Accords = accords, Description = description,
        };
    }

    /// <summary>Walks any JSON value and returns every fragrance-looking object in it (depth, size and count limited).</summary>
    public List<RawFragrance> ExtractAll(JsonElement value)
    {
        var results = new List<RawFragrance>();
        var visited = 0;
        Walk(value, 0, results, ref visited);
        return results;
    }

    private void Walk(JsonElement value, int depth, List<RawFragrance> results, ref int visited)
    {
        if (depth > MaxDepth || results.Count >= MaxResults || ++visited > MaxNodes) return;
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray()) Walk(item, depth + 1, results, ref visited);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            if (Extract(value) is { } self)
            {
                results.Add(self);
                return;
            }

            foreach (var prop in value.EnumerateObject()) Walk(prop.Value, depth + 1, results, ref visited);
        }
    }
}
