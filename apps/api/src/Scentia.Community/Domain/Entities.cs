namespace Scentia.Community.Domain;

/// <summary>One star rating (1 to 5) of one user for one fragrance. Changeable and removable by its author.</summary>
public sealed class Rating
{
    public Guid UserId { get; set; }
    public string FragranceId { get; set; } = "";
    public int Stars { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Plain numbers about the ratings of one fragrance.</summary>
public sealed record RatingTotals(int Count, int Sum);

public static class CommunityRules
{
    public const int MinStars = 1;
    public const int MaxStars = 5;

    public static bool ValidStars(int stars) => stars is >= MinStars and <= MaxStars;

    /// <summary>The average is only shown from this many ratings on; below it the page says "not enough ratings yet".</summary>
    public static double? Average(RatingTotals totals, int minimumCount) =>
        totals.Count >= Math.Max(1, minimumCount) ? Math.Round((double)totals.Sum / totals.Count, 1) : null;
}

/// <summary>The public name of a user in the community. Unique ignoring case; changeable once per period.</summary>
public sealed class Nickname
{
    public Guid UserId { get; set; }
    public string Value { get; set; } = "";

    /// <summary>Look-alike-folded copy (<see cref="NicknameRules.Skeleton"/>) used for the unique index.</summary>
    public string Normalized { get; set; } = "";

    public DateTimeOffset ChangedAt { get; set; }
}

public static class ReviewStatus
{
    public const string Pending = "pending";
    public const string Published = "published";
    public const string Rejected = "rejected";
    public const string Hidden = "hidden";
}

/// <summary>Written opinion of one user about one fragrance. Plain text only.</summary>
public sealed class Review
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FragranceId { get; set; } = "";
    public string Text { get; set; } = "";

    /// <summary>Fixed vocabulary entries as "group:value", e.g. "longevity:long".</summary>
    public string[] Chips { get; set; } = [];

    public string Status { get; set; } = ReviewStatus.Pending;

    /// <summary>Category shown to the author when a moderator rejected or hid the review.</summary>
    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A user's complaint about a published review. One per user per item.</summary>
public sealed class Report
{
    public Guid Id { get; set; }
    public Guid ReporterId { get; set; }
    public string TargetType { get; set; } = "review";
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = "";
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public static class ReviewRules
{
    public const int MinTextLength = 20;
    public const int MaxTextLength = 1500;
    public const int HeldReviews = 3;
    public const int MaxNewReviewsPerDay = 5;
    public const int MaxNoteLength = 200;

    public static readonly IReadOnlyList<string> ReasonCategories = ["spam", "abuse", "offtopic", "personal", "other"];

    public static readonly IReadOnlyDictionary<string, string[]> ChipVocabulary = new Dictionary<string, string[]>
    {
        ["longevity"] = ["short", "moderate", "long"],
        ["projection"] = ["soft", "moderate", "strong"],
        ["season"] = ["spring", "summer", "autumn", "winter"],
        ["occasion"] = ["daily", "work", "evening", "special"],
    };

    // A small local list, no outside service. Extended by the owner as needed.
    private static readonly string[] Blocked = ["viagra", "casino", "bahis", "kumar", "whatsapp", "telegram"];

    private static readonly System.Text.RegularExpressions.Regex Link = new(
        @"(https?:|www\.|ftp:|javascript:|data:|vbscript:|file:|mailto:|tel:|\]\(|@|\b[a-z0-9-]+\.(com|net|org|io|co|info|xyz|ru|tr|me|ly|shop|store|click|top)\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.Compiled);

    public enum TextProblem { None, TooShort, TooLong, Markup, Link, Blocked }

    /// <summary>Trims the text and checks it. Rejects instead of changing it, so nothing is silently altered.</summary>
    public static TextProblem CheckText(string? raw, out string text) => CheckPlain(raw, MinTextLength, MaxTextLength, out text);

    /// <summary>The same plain-text rules for any short public text (review, collection name or description).</summary>
    public static TextProblem CheckPlain(string? raw, int min, int max, out string text)
    {
        text = (raw ?? "").Trim();
        if (text.Length < min) return TextProblem.TooShort;
        if (text.Length > max) return TextProblem.TooLong;
        if (text.Any(c => c is '<' or '>' || (char.IsControl(c) && c is not '\n' && c is not '\r' && c is not '\t'))) return TextProblem.Markup;
        if (Link.IsMatch(text)) return TextProblem.Link;
        var lower = text.ToLowerInvariant();
        if (Blocked.Any(lower.Contains)) return TextProblem.Blocked;
        return TextProblem.None;
    }

    /// <summary>Keeps only known chips, one per group; returns null when any chip is unknown.</summary>
    public static string[]? CheckChips(IEnumerable<string>? chips)
    {
        var result = new List<string>();
        foreach (var chip in chips ?? [])
        {
            var parts = (chip ?? "").Split(':');
            if (parts.Length != 2 || !ChipVocabulary.TryGetValue(parts[0], out var values) || !values.Contains(parts[1])) return null;
            if (result.Any(c => c.StartsWith(parts[0] + ":", StringComparison.Ordinal)) && parts[0] != "season") return null;
            if (!result.Contains(chip!)) result.Add(chip!);
        }

        return result.ToArray();
    }

    /// <summary>A review is held for a moderator while the author has fewer than <see cref="HeldReviews"/> approved ones.</summary>
    public static string StatusFor(int approvedReviewsOfAuthor) => approvedReviewsOfAuthor >= HeldReviews ? ReviewStatus.Published : ReviewStatus.Pending;
}

public static class NicknameRules
{
    public const int MinLength = 3;
    public const int MaxLength = 24;

    // Role, staff and brand words (English and Turkish). A nickname is refused when its skeleton equals one of these.
    private static readonly string[] Reserved =
    [
        "admin", "administrator", "moderator", "mod", "scentia", "support", "staff", "system", "root", "owner",
        "official", "team", "helpdesk", "security", "verified", "bot", "anonymous", "deleted", "unknown", "everyone", "null", "undefined",
        "superuser", "webmaster", "founder", "editor", "service", "billing", "payments", "privacy", "legal", "abuse", "noreply",
        "yonetici", "yonetim", "destek", "kurucu", "sahip", "resmi", "guvenlik", "ekip", "moderatör", "editör", "anonim", "bilinmeyen", "herkes",
    ];

    // Words whose presence anywhere in the skeleton is refused: impersonation of the service and the clearest slurs and insults.
    // Kept short on purpose: a substring rule also hits innocent names (Scunthorpe problem), so words that sit inside ordinary
    // names ("dick", "cunt", "nazi" inside Nazim) are in WholeBlocked instead and only match as the whole nickname.
    private static readonly string[] BlockedParts =
        ["scentia", "nigger", "faggot", "whore", "bitch", "fuck", "hitler", "orospu", "pezevenk", "yarrak", "siktir", "amcik"];

    private static readonly string[] WholeBlocked = ["cunt", "dick", "nazi", "rapist", "slut", "shit", "sik", "amk", "nigga", "gavat", "ibne"];

    private static readonly HashSet<string> ReservedSkeletons = Reserved.Concat(WholeBlocked).Select(Skeleton).ToHashSet();
    private static readonly string[] BlockedPartSkeletons = BlockedParts.Select(Skeleton).ToArray();

    /// <summary>Lower case. Used only to tell a capitalisation-only change from a real one.</summary>
    public static string Normalize(string value) => value.ToLowerInvariant();

    /// <summary>
    /// What a nickname looks like at a glance: lower case, Turkish letters and look-alike digits and letters folded together
    /// (0 and o, 1 and l and i, rn and m, vv and w), separators dropped. Two nicknames with the same skeleton are treated as one,
    /// so "Admin", "Adm1n", "AdrnIN" and "a.d.m.i.n" cannot be told apart from the reserved word or from each other.
    /// </summary>
    public static string Skeleton(string value)
    {
        var sb = new System.Text.StringBuilder(value.Length);
        foreach (var raw in value.ToLowerInvariant())
        {
            var c = raw switch
            {
                'ı' => 'i', 'ö' => 'o', 'ü' => 'u', 'ş' => 's', 'ç' => 'c', 'ğ' => 'g',
                '0' => 'o', '1' => 'l', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '8' => 'b',
                'i' => 'l', 'j' => 'l',
                _ => raw,
            };
            if (c is '_' or '.' or '-') continue;
            sb.Append(c);
        }

        return sb.ToString().Replace("rn", "m", StringComparison.Ordinal).Replace("vv", "w", StringComparison.Ordinal);
    }

    /// <summary>Latin letters (including Turkish and other European ones), digits, underscore, dot and dash; 3 to 24 characters; not a reserved word, a blocked word or a look-alike of one.</summary>
    public static bool Valid(string? value, out string nickname)
    {
        nickname = (value ?? "").Trim();
        if (nickname.Length is < MinLength or > MaxLength) return false;
        // Other scripts are refused: a Cyrillic "a" looks exactly like a Latin one.
        if (!nickname.All(c => (char.IsLetter(c) && c < '\u0250') || (c is >= '0' and <= '9') || c is '_' or '.' or '-')) return false;
        if (!nickname.Any(char.IsLetter)) return false;
        var skeleton = Skeleton(nickname);
        return !ReservedSkeletons.Contains(skeleton) && !BlockedPartSkeletons.Any(part => skeleton.Contains(part, StringComparison.Ordinal));
    }
}


/// <summary>A named list of fragrances. Private by default; public ones have a page anyone can open.</summary>
public sealed class Collection
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsPublic { get; set; }

    /// <summary>Set by a moderator after a report; the page then answers 404 and the owner can only delete.</summary>
    public bool Hidden { get; set; }

    /// <summary>A public collection waits for a moderator (same rule as reviews); its page answers 404 and only the owner sees it.</summary>
    public bool Held { get; set; }

    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CollectionItem
{
    public Guid CollectionId { get; set; }
    public string FragranceId { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
}

public static class CollectionRules
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 60;
    public const int MaxDescriptionLength = 300;
    public const int MaxItems = 100;
    public const int FreeLimit = 10;
    public const int PaidLimit = 50;

    public static int LimitFor(string planCode) => planCode == "free" ? FreeLimit : PaidLimit;
}
