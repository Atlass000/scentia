using System.Text.RegularExpressions;

namespace Scentia.Catalog.Application;

/// <summary>A photo offered by an open source. Kept only with a reusable licence, an author and the page it came from.</summary>
public sealed record CandidatePhoto(string Url, string Licence, string? Author, string? SourceUrl);

/// <summary>
/// One perfume as an open source describes it. It carries no notes on purpose: open sources do not give reliable notes,
/// and nothing is invented (AGENTS.md rule 3). <see cref="Licence"/> is the licence of the data, the photo has its own.
/// </summary>
public sealed record CandidateRecord(
    string Name, string Brand, int? Year, string Source, string SourceId, string Licence, string? Author, DateTimeOffset RetrievedAt,
    CandidatePhoto? Photo = null, string? Url = null);

/// <summary>One page of changes. <see cref="NextCursor"/> is where the next run starts (null: nothing changed, keep the old cursor).</summary>
public sealed record CandidateBatch(IReadOnlyList<CandidateRecord> Records, DateTimeOffset? NextCursor);

/// <summary>An open data source that can list records changed since a moment. Read-only, rate limited, never publishes.</summary>
public interface ICatalogSource
{
    /// <summary>Short stable id such as <c>wikidata</c>; stored with every staged record.</summary>
    string Id { get; }

    Task<CandidateBatch> FetchChangedSinceAsync(DateTimeOffset? since, int limit, CancellationToken ct);
}

/// <summary>The licences we accept (design 2026-12-20): CC0, CC BY, CC BY-SA, public domain and ODbL. Anything else, including NC and ND, is refused.</summary>
public static partial class LicenceRules
{
    public const string Cc0 = "CC0";
    public const string CcBy = "CC BY";
    public const string CcBySa = "CC BY-SA";
    public const string PublicDomain = "Public domain";
    public const string Odbl = "ODbL";

    /// <summary>Not an open licence: the sender of a CSV gave written permission and an admin confirmed it when importing. Only <c>csv:</c> sources may use it.</summary>
    public const string Permission = "Permission";

    [GeneratedRegex(@"^cc by( sa)?(?: \d(?:\.\d)?(?: (?!nc|nd)[a-z]{2,3})?)?$")]
    private static partial Regex CcByPattern();

    [GeneratedRegex(@"^cc0( \d(\.\d)?)?$|^cc zero( \d(\.\d)?)?$")]
    private static partial Regex Cc0Pattern();

    [GeneratedRegex(@"^odbl( \d(\.\d)?)?$|^open database licen[cs]e( \d(\.\d)?)?$")]
    private static partial Regex OdblPattern();

    /// <summary>Returns the canonical name of an allowed licence, or null when it is not on the list (or unknown).</summary>
    public static string? Canonical(string? licence)
    {
        if (string.IsNullOrWhiteSpace(licence) || licence.Length > 80) return null;
        var text = Regex.Replace(licence.Trim().ToLowerInvariant().Replace('-', ' ').Replace('_', ' '), @"\s+", " ");
        text = Regex.Replace(text, @" licen[cs]e$", "");
        if (Cc0Pattern().IsMatch(text)) return Cc0;
        if (OdblPattern().IsMatch(text)) return Odbl;
        if (text is "public domain" or "pd" or "pdm" or "public domain mark" or "cc pdm" or "cc pdm 1.0" or "pdm 1.0" or "public domain mark 1.0") return PublicDomain;
        var m = CcByPattern().Match(text);
        if (m.Success) return m.Groups[1].Success ? CcBySa : CcBy;
        return null;
    }

    public static bool IsAllowed(string? licence) => Canonical(licence) is not null;

    /// <summary>CC BY and CC BY-SA need the author named. The others do not, but we still show the author when we have one.</summary>
    public static bool NeedsAuthor(string canonical) => canonical is CcBy or CcBySa;
}

/// <summary>A candidate that passed the rules, in the shape we store.</summary>
public sealed record CleanCandidate(
    string Name, string Brand, int? Year, string Source, string SourceId, string Licence, string? Author, string? Url, DateTimeOffset RetrievedAt,
    CandidatePhoto? Photo, string NameKey);

public enum CandidateVerdict { Ok, MissingName, MissingBrand, BadSource, BadLicence, BadYear }

/// <summary>Checks and cleans what a source gave. Pure; unit tested. External text is untrusted (ASVS V12).</summary>
public static partial class CandidateRules
{
    public const int MaxName = 200, MaxBrand = 100, MaxAuthor = 200, MaxUrl = 500;

    [GeneratedRegex(@"^(?:[a-z0-9-]{1,32}|csv:[a-z0-9][a-z0-9-]{0,27})$")]
    private static partial Regex SafeSource();

    [GeneratedRegex(@"^[A-Za-z0-9._~:-]{1,100}$")]
    private static partial Regex SafeId();

    /// <summary>
    /// <paramref name="allowPermission"/> lets a <c>csv:</c> source use the licence value <c>permission</c> (the admin confirmed written permission for the file).
    /// Every other source, and every call without it, needs an allowed open licence.
    /// </summary>
    public static (CandidateVerdict Verdict, CleanCandidate? Clean) Check(CandidateRecord raw, DateTimeOffset now, bool allowPermission = false)
    {
        allowPermission = allowPermission && (raw.Source ?? "").StartsWith("csv:", StringComparison.Ordinal);
        var name = TextNormalizer.Clean(raw.Name, MaxName);
        if (name is null || TextNormalizer.Normalize(name).Length == 0) return (CandidateVerdict.MissingName, null);
        var brand = TextNormalizer.Clean(raw.Brand, MaxBrand);
        if (brand is null || TextNormalizer.Normalize(brand).Length == 0) return (CandidateVerdict.MissingBrand, null);
        if (!SafeSource().IsMatch(raw.Source ?? "") || !SafeId().IsMatch(raw.SourceId ?? "")) return (CandidateVerdict.BadSource, null);
        var licence = CanonicalOrPermission(raw.Licence, allowPermission);
        if (licence is null) return (CandidateVerdict.BadLicence, null);
        if (raw.Year is { } y && (y < 1000 || y > now.Year + 1)) return (CandidateVerdict.BadYear, null);

        brand = FragranceFactory.CanonicalHouse(brand);
        name = FragranceFactory.CleanName(name, brand);
        var nameKey = TextNormalizer.Normalize(brand + " " + name);
        return (CandidateVerdict.Ok, new CleanCandidate(
            name, brand, raw.Year, raw.Source!, raw.SourceId!, licence, TextNormalizer.Clean(raw.Author, MaxAuthor), SafeHttps(raw.Url),
            raw.RetrievedAt, CleanPhoto(raw.Photo, allowPermission), nameKey));
    }

    /// <summary>Keeps a photo only with an allowed licence, an https address, the page it came from and (for CC BY and CC BY-SA) an author. Otherwise the record has no photo.</summary>
    public static CandidatePhoto? CleanPhoto(CandidatePhoto? photo, bool allowPermission = false)
    {
        if (photo is null) return null;
        var licence = CanonicalOrPermission(photo.Licence, allowPermission);
        var url = SafeHttps(photo.Url);
        var page = SafeHttps(photo.SourceUrl);
        var author = TextNormalizer.Clean(photo.Author, MaxAuthor);
        if (licence is null || url is null || page is null) return null;
        if (LicenceRules.NeedsAuthor(licence) && author is null) return null;
        return new CandidatePhoto(url, licence, author, page);
    }

    private static string? CanonicalOrPermission(string? licence, bool allowPermission) =>
        allowPermission && string.Equals(licence?.Trim(), "permission", StringComparison.OrdinalIgnoreCase) ? LicenceRules.Permission : LicenceRules.Canonical(licence);

    public static string? SafeHttps(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxUrl) return null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        return uri.AbsoluteUri.Length <= MaxUrl ? uri.AbsoluteUri : null;
    }
}
