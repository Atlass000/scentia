using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Api;

public sealed record NoteDto(string? Id, string Name);

public sealed record PyramidDto(IReadOnlyList<NoteDto> Top, IReadOnlyList<NoteDto> Heart, IReadOnlyList<NoteDto> Base, IReadOnlyList<NoteDto> Other);

public sealed record AccordDto(string Name, double? Strength);

public sealed record SourceDto(string Source, string? Url, string Attribution, string License);

public sealed record FragranceDto(
    string Id, string Name, string House, int? Year, string? Concentration, string? Gender, string? Category,
    string? Family, string? Description, IReadOnlyList<string> Perfumers, PyramidDto Notes,
    IReadOnlyList<AccordDto> Accords, IReadOnlyList<SourceDto> Sources);

public sealed record SearchResultDto(double Score, IReadOnlyList<string> MatchedNoteIds, FragranceDto Fragrance);

public sealed record SearchResponse(IReadOnlyList<SearchResultDto> Results, bool Enriched);

/// <summary>Public catalog endpoints. Read-only, anonymous by design, rate limited; input is validated against the vocabulary.</summary>
public static partial class CatalogEndpoints
{
    public const string PublicPolicy = "public";
    public const string SearchPolicy = "search";
    public const int MaxNotesPerSearch = 4;
    public const int SitemapLimit = 5000;

    [GeneratedRegex("^[a-z0-9-]{1,200}$")]
    private static partial Regex IdPattern();

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1");
        var vocabulary = NoteVocabulary.Default;

        group.MapGet("/notes", (HttpContext http, string? lang) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            Cache(http, 3600);
            var tr = language == "tr";
            return Results.Ok(new
            {
                families = vocabulary.Families.Select(f => new { id = f.Id, name = tr ? f.Tr : f.En }),
                notes = vocabulary.Notes
                    .Select(n => new { id = n.Id, family = n.Family, name = tr ? n.Tr : n.En })
                    .OrderBy(n => TextNormalizer.Normalize(n.name), StringComparer.Ordinal),
            });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/fragrances/search", async (HttpContext http, string? notes, string? preference, string? lang, SearchService search, CancellationToken ct) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (!TryPreference(preference, out var pref)) return Invalid("preference", "Use both, niche or designer.");
            if (string.IsNullOrWhiteSpace(notes) || notes.Length > 400) return Invalid("notes", "Pick 1 to 4 notes.");
            var ids = notes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
            if (ids.Count is 0 or > MaxNotesPerSearch) return Invalid("notes", "Pick 1 to 4 notes.");
            if (ids.Any(id => !vocabulary.Contains(id))) return Invalid("notes", "Unknown note.");

            var result = await search.SearchAsync(ids, pref, ct);
            Cache(http, 60);
            return Results.Ok(new SearchResponse(
                result.Results.Select(r => new SearchResultDto(r.Score, r.MatchedNoteIds, ToDto(r.Fragrance, vocabulary, language))).ToList(),
                result.Enriched));
        }).AllowAnonymous().RequireRateLimiting(SearchPolicy);

        // For the sitemap: ids only, capped.
        group.MapGet("/fragrances/ids", async (HttpContext http, ICatalogStore store, CancellationToken ct) =>
        {
            var ids = await store.ListPublishedIdsAsync(SitemapLimit, ct);
            Cache(http, 3600);
            return Results.Ok(new { ids });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/fragrances/{id}", async (HttpContext http, string id, string? lang, ICatalogStore store, CancellationToken ct) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (!IdPattern().IsMatch(id)) return Results.NotFound();
            var f = await store.GetPublishedAsync(id, ct);
            if (f is null) return Results.NotFound();
            Cache(http, 300);
            return Results.Ok(ToDto(f, vocabulary, language));
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        return app;
    }

    private static void Cache(HttpContext http, int seconds) =>
        http.Response.Headers.CacheControl = $"public, max-age={seconds}";

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static bool TryLang(string? lang, out string language)
    {
        language = lang ?? "en";
        return language is "en" or "tr";
    }

    private static bool TryPreference(string? value, out Preference preference)
    {
        preference = Preference.Both;
        return value is null || value switch
        {
            "both" => true,
            "niche" => (preference = Preference.Niche) == Preference.Niche,
            "designer" => (preference = Preference.Designer) == Preference.Designer,
            _ => false,
        };
    }

    private static FragranceDto ToDto(Fragrance f, NoteVocabulary vocabulary, string lang)
    {
        List<NoteDto> Tier(Tier tier) => f.NotesOf(tier).Select(id => new NoteDto(id, vocabulary.NameOf(id, lang))).ToList();
        var other = Tier(Domain.Tier.Untiered)
            .Concat(f.UnmappedNotes.Select(n => new NoteDto(null, n)))
            .ToList();
        return new FragranceDto(
            f.Id, f.Name, f.House, f.Year, f.Concentration, f.Gender?.ToString().ToLowerInvariant(), f.Category?.ToString().ToLowerInvariant(),
            f.Family, f.Description, f.Perfumers,
            new PyramidDto(Tier(Domain.Tier.Top), Tier(Domain.Tier.Heart), Tier(Domain.Tier.Base), other),
            f.Accords.OrderByDescending(a => a.Strength ?? 0).Select(a => new AccordDto(a.Name, a.Strength)).ToList(),
            f.Sources.Select(s => new SourceDto(s.Source, s.Url, s.Attribution, s.License)).ToList());
    }
}
