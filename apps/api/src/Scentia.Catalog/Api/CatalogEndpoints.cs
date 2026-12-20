using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Catalog.Application;
using System.Security.Claims;
using Scentia.Catalog.Infrastructure;
using Scentia.Catalog.Infrastructure.Sources;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Api;

public sealed record NoteDto(string? Id, string Name);

public sealed record PyramidDto(IReadOnlyList<NoteDto> Top, IReadOnlyList<NoteDto> Heart, IReadOnlyList<NoteDto> Base, IReadOnlyList<NoteDto> Other);

public sealed record AccordDto(string Name, double? Strength);

public sealed record SourceDto(string Source, string? Url, string Attribution, string License);

/// <summary>An open-data photo with what the licence requires us to show: who made it, under which licence, and the page it came from.</summary>
public sealed record PhotoDto(string Url, string Author, string Licence, string SourceUrl);

public sealed record FragranceDto(
    string Id, string Name, string House, int? Year, string? Concentration, string? Gender, string? Category,
    string? Family, string? Description, IReadOnlyList<string> Perfumers, PyramidDto Notes,
    IReadOnlyList<AccordDto> Accords, IReadOnlyList<SourceDto> Sources, PhotoDto? Photo = null);

/// <summary><c>Intensity</c> and <c>SeasonsEstimated</c> are derived by a fixed rule (see Estimates) and must be shown as estimates; null/empty when unknown.</summary>
public sealed record SearchResultDto(double Score, IReadOnlyList<string> MatchedNoteIds, FragranceDto Fragrance, string? Intensity, IReadOnlyList<string> SeasonsEstimated);

public sealed record ReasonDto(string Code, IReadOnlyList<string> Ids, bool Estimated);

public sealed record RecommendationDto(
    double Score, IReadOnlyList<string> SharedNoteIds, IReadOnlyList<BecauseDto> BecauseOf, IReadOnlyList<ReasonDto> Reasons, FragranceDto Fragrance);

public sealed record BecauseDto(string Id, string Name);

public sealed record SimilarDto(double Score, IReadOnlyList<string> SharedNoteIds, FragranceDto Fragrance);

public sealed record QuotaDto(bool Anonymous, int RemainingToday, int? RemainingThisMonth);

public sealed record AskPartDto(string Kind, string Value, string Label, bool Negated, string Key);

public sealed record AskSuggestionDto(string Id, string Name);

/// <summary>Suggestions are only filled when the sentence has season, intensity or gender words but no note: the most common notes among matching published fragrances.</summary>
public sealed record AskResponse(IReadOnlyList<AskPartDto> Understood, IReadOnlyList<string> Unknown, string Level, IReadOnlyList<SearchResultDto> Results, IReadOnlyList<AskSuggestionDto> Suggestions);

public sealed record SearchResponse(IReadOnlyList<SearchResultDto> Results, bool Enriched, QuotaDto Quota);

/// <summary>Public catalog endpoints. Read-only, anonymous by design, rate limited; input is validated against the vocabulary.</summary>
public static partial class CatalogEndpoints
{
    public const string PublicPolicy = "public";
    public const string SearchPolicy = "search";
    public const int MaxNotesPerSearch = 4;
    public const int MaxAvoidNotes = 10;
    public const int MaxSimilar = 12;
    /// <summary>Same name as Library's per-user rate limit policy (modules do not reference each other).</summary>
    public const string MePolicy = "me";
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

        group.MapGet("/fragrances/search", async (HttpContext http, ClaimsPrincipal principal, string? notes, string? avoid, string? intensity, string? season, string? preference, string? lang, SearchService search, ISearchGate gate, CancellationToken ct) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (!TryPreference(preference, out var pref)) return Invalid("preference", "Use both, niche or designer.");
            if (string.IsNullOrWhiteSpace(notes) || notes.Length > 400) return Invalid("notes", "Pick 1 to 4 notes.");
            var ids = notes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
            if (ids.Count is 0 or > MaxNotesPerSearch) return Invalid("notes", "Pick 1 to 4 notes.");
            if (ids.Any(id => !vocabulary.Contains(id))) return Invalid("notes", "Unknown note.");
            var avoidIds = new List<string>();
            if (!string.IsNullOrWhiteSpace(avoid))
            {
                if (avoid.Length > 400) return Invalid("avoid", "Choose at most 10 notes to avoid.");
                avoidIds = avoid.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
                if (avoidIds.Count > MaxAvoidNotes) return Invalid("avoid", "Choose at most 10 notes to avoid.");
                if (avoidIds.Any(id => !vocabulary.Contains(id))) return Invalid("avoid", "Unknown note.");
                if (avoidIds.Intersect(ids).Any()) return Invalid("avoid", "A note cannot be both wanted and avoided.");
            }

            Intensity? wantedIntensity = null;
            if (!string.IsNullOrEmpty(intensity))
            {
                if (!Enum.TryParse<Intensity>(intensity, ignoreCase: true, out var parsedIntensity) || !Enum.IsDefined(parsedIntensity) || intensity.Length > 10) return Invalid("intensity", "Use light, moderate or strong.");
                wantedIntensity = parsedIntensity;
            }

            Season? wantedSeason = null;
            if (!string.IsNullOrEmpty(season))
            {
                if (!Enum.TryParse<Season>(season, ignoreCase: true, out var parsedSeason) || !Enum.IsDefined(parsedSeason) || season.Length > 10) return Invalid("season", "Use spring, summer, autumn or winter.");
                wantedSeason = parsedSeason;
            }

            // Plan limits: only searches that passed validation are counted, and a search that fails on our side is refunded.
            Guid? userId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
            var visitorToken = userId is null ? http.Request.Cookies[VisitorAllowanceCookie.Name] : null;
            var admission = await gate.AdmitAsync(userId, http.Connection.RemoteIpAddress?.ToString(), visitorToken, ct);
            if (!admission.Allowed)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: admission.DenyReason switch
                    {
                        "visitor_monthly" => "This month's free searches are used up. Create a free account to keep searching.",
                        _ when admission.Anonymous => "Daily search limit reached. Create a free account to keep searching.",
                        _ => $"Your {admission.DenyReason} search limit is used up.",
                    },
                    extensions: new Dictionary<string, object?>
                    {
                        ["reason"] = admission.DenyReason,
                        ["anonymous"] = admission.Anonymous,
                        ["resetsAt"] = admission.ResetsAt,
                    });
            }

            SearchResult result;
            try
            {
                result = await search.SearchAsync(new SearchCriteria(ids, pref, avoidIds, wantedIntensity, wantedSeason), ct);
                await gate.CompleteAsync(admission, ids, pref.ToString().ToLowerInvariant(), result.Results.Select(r => r.Fragrance.Id).ToList(), ct);
            }
            catch
            {
                await gate.RefundAsync(admission, CancellationToken.None);
                throw;
            }

            // The visitor's monthly count moves only now that the search succeeded (a failed search left the cookie as it was).
            if (admission.VisitorToken is { } newToken)
            {
                http.Response.Cookies.Append(VisitorAllowanceCookie.Name, newToken, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    Expires = admission.VisitorTokenExpires,
                    IsEssential = true,
                });
            }

            // Personal answer (it carries the caller's remaining searches): never stored by shared caches.
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(new SearchResponse(
                result.Results.Select(r => new SearchResultDto(r.Score, r.MatchedNoteIds, ToDto(r.Fragrance, vocabulary, language), Estimates.IntensityOf(r.Fragrance)?.ToString().ToLowerInvariant(), SeasonNames(r.Fragrance, vocabulary))).ToList(),
                result.Enriched,
                new QuotaDto(admission.Anonymous, admission.RemainingToday, admission.RemainingThisMonth)));
        }).AllowAnonymous().RequireRateLimiting(SearchPolicy);

        // For the sitemap: ids only, capped.
        group.MapGet("/fragrances/ids", async (HttpContext http, ICatalogStore store, CancellationToken ct) =>
        {
            var ids = await store.ListPublishedIdsAsync(SitemapLimit, ct);
            Cache(http, 3600);
            return Results.Ok(new { ids });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // Our own catalog only: no outside source, no quota, no history. Paged and bounded so one request cannot walk the table.
        group.MapGet("/catalog/search", async (HttpContext http, string? q, string? brand, string? family, string? gender, string? note, int? page, ICatalogBrowse browse, CancellationToken ct) =>
        {
            if (q is { Length: > 100 }) return Invalid("q", "At most 100 characters.");
            if (brand is not null && !IdPattern().IsMatch(brand)) return Invalid("brand", "Not a brand id.");
            if (family is { Length: > 60 }) return Invalid("family", "Too long.");
            if (note is not null && !IdPattern().IsMatch(note)) return Invalid("note", "Not a note id.");
            Gender? parsedGender = null;
            if (!string.IsNullOrEmpty(gender))
            {
                if (!Enum.TryParse<Gender>(gender, true, out var gv) || !Enum.IsDefined(gv) || !gender.All(char.IsLetter)) return Invalid("gender", "Use feminine, masculine or unisex.");
                parsedGender = gv;
            }

            if (page is < 1 or > ICatalogBrowse.MaxPage) return Invalid("page", $"Use 1 to {ICatalogBrowse.MaxPage}.");
            var result = await browse.SearchAsync(new CatalogQuery(q, brand, family, parsedGender, note, page ?? 1), ct);
            Cache(http, 300);
            return Results.Ok(result);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // F8: a sentence becomes the same structured query as the finder. Rule-based, our catalog only, nothing stored or logged.
        group.MapGet("/catalog/ask", async (HttpContext http, string? q, string? lang, string? skip, ICatalogStore store, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(q)) return Invalid("q", "Write what you are looking for.");
            if (q.Length > QueryUnderstanding.MaxLength) return Invalid("q", $"At most {QueryUnderstanding.MaxLength} characters.");
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            // Parts the person removed from the understood list: at most 10 keys such as "note:vanilla" or "-note:rose".
            var skipped = (skip ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(10).Where(k => k.Length <= 60).ToHashSet();
            var u = QueryUnderstanding.Understand(q, vocabulary, skipped);
            var labels = u.Parts.Select(p => new AskPartDto(p.Kind, p.Value, PartLabel(p, vocabulary, language), p.Negated, QueryUnderstanding.PartKey(p))).ToList();
            var wanted = u.NoteIds.ToList();
            if (wanted.Count == 0 && u.Families.Count > 0)
            {
                wanted = vocabulary.Notes.Where(n => u.Families.Contains(n.Family)).Select(n => n.Id).Where(id => !u.AvoidNoteIds.Contains(id)).ToList();
            }

            var results = new List<SearchResultDto>();
            if (wanted.Count > 0)
            {
                var found = await store.FindByNotesAsync(wanted, 500, ct);
                var ranked = Ranker.Rank(found, new SearchCriteria(wanted, u.Preference, u.AvoidNoteIds, u.Intensity, u.Season), vocabulary);
                if (u.Gender is { } g)
                {
                    ranked = ranked.Where(r => r.Fragrance.Gender == g || r.Fragrance.Gender == Gender.Unisex).ToList();
                }

                results = ranked.Take(24).Select(r => new SearchResultDto(r.Score, r.MatchedNoteIds, ToDto(r.Fragrance, vocabulary, language), Estimates.IntensityOf(r.Fragrance)?.ToString().ToLowerInvariant(), SeasonNames(r.Fragrance, vocabulary))).ToList();
            }

            var level = !u.HasCriteria ? "none" : (wanted.Count == 0 ? "needs_note" : (u.Unknown.Count > 0 ? "partial" : "all"));
            var suggestions = level == "needs_note" && u.Families.Count == 0 ? await SuggestNotesAsync(store, u, vocabulary, language, ct) : [];
            Cache(http, 300);
            return Results.Ok(new AskResponse(labels, u.Unknown, level, results, suggestions));
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/catalog/sitemap", async (HttpContext http, ICatalogBrowse browse, CancellationToken ct) =>
        {
            Cache(http, 3600);
            return Results.Ok(await browse.SitemapAsync(SitemapLimit, ct));
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/catalog/brands", async (HttpContext http, ICatalogBrowse browse, CancellationToken ct) =>
        {
            Cache(http, 300);
            return Results.Ok(new { brands = await browse.BrandsAsync(ct) });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/catalog/brands/{slug}", async (HttpContext http, string slug, int? page, ICatalogBrowse browse, CancellationToken ct) =>
        {
            if (!IdPattern().IsMatch(slug)) return Results.NotFound();
            if (page is < 1 or > ICatalogBrowse.MaxPage) return Invalid("page", $"Use 1 to {ICatalogBrowse.MaxPage}.");
            if (await browse.BrandAsync(slug, ct) is not { } b) return Results.NotFound();
            var items = await browse.SearchAsync(new CatalogQuery(null, slug, null, null, null, page ?? 1), ct);
            Cache(http, 300);
            return Results.Ok(new { brand = b, fragrances = items });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        group.MapGet("/fragrances/{id}", async (HttpContext http, string id, string? lang, ICatalogStore store, PhotoStore photos, CancellationToken ct) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (!IdPattern().IsMatch(id)) return Results.NotFound();
            var f = await store.GetPublishedAsync(id, ct);
            if (f is null) return Results.NotFound();
            Cache(http, 300);
            return Results.Ok(ToDto(f, vocabulary, language, photos));
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // Our own copy of the approved photo. Served only for a published fragrance; the type comes from the file we stored, never from the request.
        group.MapGet("/fragrances/{id}/photo", async (HttpContext http, string id, ICatalogStore store, PhotoStore photos, CancellationToken ct) =>
        {
            if (!IdPattern().IsMatch(id)) return Results.NotFound();
            if (await store.GetPublishedAsync(id, ct) is null || photos.Find(id) is not var (path, contentType)) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan), contentType);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // Where to buy (F7): our own database only; prices older than 72 hours are hidden, never shown as current.
        group.MapGet("/fragrances/{id}/offers", async (HttpContext http, string id, CatalogOffers offers, CancellationToken ct) =>
        {
            if (!IdPattern().IsMatch(id)) return Results.NotFound();
            var result = await offers.GetPublicAsync(id, ct);
            if (result is null) return Results.NotFound();
            Cache(http, 300);
            return Results.Ok(result);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // Fragrances like this one. Reads our own database only (no outside source), so it does not use a search; rate limited like other reads.
        group.MapGet("/fragrances/{id}/similar", async (HttpContext http, string id, int? limit, string? lang, ICatalogStore store, CancellationToken ct) =>
        {
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (limit is < 1 or > MaxSimilar) return Invalid("limit", "Use 1 to 12.");
            if (!IdPattern().IsMatch(id)) return Results.NotFound();
            var target = await store.GetPublishedAsync(id, ct);
            if (target is null) return Results.NotFound();
            var candidates = await store.FindByNotesAsync(target.NoteIds.ToList(), 500, ct);
            var similar = SimilarFragrances.Find(target, candidates, limit ?? 6);
            Cache(http, 300);
            return Results.Ok(new { results = similar.Select(s => new SimilarDto(s.Score, s.SharedNoteIds, ToDto(s.Fragrance, vocabulary, language))).ToList() });
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        // "For you": needs a signed-in user (deny-by-default policy), reads only that user's favorites, stores nothing.
        group.MapGet("/me/recommendations", async (ClaimsPrincipal principal, int? limit, string? lang, Recommender recommender, CancellationToken ct) =>
        {
            if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
            if (!TryLang(lang, out var language)) return Invalid("lang", "Use en or tr.");
            if (limit is < 1 or > Recommender.MaxLimit) return Invalid("limit", "Use 1 to 20.");
            var items = await recommender.ForUserAsync(userId, limit ?? 10, ct);
            return Results.Ok(new
            {
                results = items.Select(r => new RecommendationDto(
                    r.Score, r.SharedNoteIds, r.BecauseOf.Select(b => new BecauseDto(b.Id, b.Name)).ToList(),
                    r.Reasons.Select(x => new ReasonDto(x.Code, x.Ids, x.Estimated)).ToList(), ToDto(r.Fragrance, vocabulary, language))).ToList(),
            });
        }).RequireRateLimiting(MePolicy);

        return app;
    }

    /// <summary>
    /// For a sentence with only season, intensity or gender words: the notes that occur most often in published fragrances that match those words
    /// (seasons and intensity are estimates, see Estimates). Nothing is invented; with no matching fragrance the list is empty.
    /// </summary>
    private static async Task<IReadOnlyList<AskSuggestionDto>> SuggestNotesAsync(ICatalogStore store, UnderstoodQuery u, NoteVocabulary vocabulary, string lang, CancellationToken ct)
    {
        const int Max = 6;
        var ids = await store.ListPublishedIdsAsync(500, ct);
        if (ids.Count == 0) return [];
        var found = (await store.GetManyAsync(ids.ToList(), ct)).Values.Where(f => f.Status == FragranceStatus.Published);
        var matching = found.Where(f =>
            (u.Season is not { } season || Estimates.SeasonsOf(f, vocabulary).Contains(season))
            && (u.Intensity is not { } intensity || Estimates.IntensityOf(f) == intensity)
            && (u.Gender is not { } gender || f.Gender == gender || f.Gender == Gender.Unisex));
        return matching.SelectMany(f => f.NoteIds.Distinct())
            .Where(id => vocabulary.Contains(id) && !u.AvoidNoteIds.Contains(id))
            .GroupBy(id => id).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(Max).Select(g => new AskSuggestionDto(g.Key, vocabulary.NameOf(g.Key, lang))).ToList();
    }

    private static IReadOnlyList<string> SeasonNames(Fragrance f, NoteVocabulary vocabulary) =>
        Estimates.SeasonsOf(f, vocabulary).OrderBy(s => s).Select(s => s.ToString().ToLowerInvariant()).ToList();

    private static string PartLabel(UnderstoodPart p, NoteVocabulary vocabulary, string lang) => p.Kind switch
    {
        "note" => vocabulary.NameOf(p.Value, lang),
        "family" => vocabulary.Families.FirstOrDefault(f => f.Id == p.Value) is { } f ? (lang == "tr" ? f.Tr : f.En) : p.Value,
        _ => p.Value,
    };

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

    private static FragranceDto ToDto(Fragrance f, NoteVocabulary vocabulary, string lang, PhotoStore? photos = null)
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
            f.Sources.Select(s => new SourceDto(s.Source, s.Url, s.Attribution, s.License)).ToList(),
            PhotoOf(f, photos));
    }

    /// <summary>Only a photo with all its licence facts is shown. A missing author (only allowed for CC0 and public domain) is shown as "unknown author" by the web app, never invented.</summary>
    /// <summary>The address is always our own endpoint, and only once the file is stored: nothing is hot-linked.</summary>
    private static PhotoDto? PhotoOf(Fragrance f, PhotoStore? photos) =>
        photos is not null && f.PhotoLicence is { } licence && f.PhotoSourceUrl is { } page && f.PhotoUrl is not null && photos.Exists(f.Id)
            ? new PhotoDto($"/api/v1/fragrances/{f.Id}/photo", f.PhotoAuthor ?? "", licence, page)
            : null;
}
