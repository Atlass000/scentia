namespace Scentia.Library.Domain;

/// <summary>A fragrance a user saved. The fragrance id points into the catalog (no database link across modules).</summary>
public sealed class Favorite
{
    public Guid UserId { get; set; }
    public string FragranceId { get; set; } = "";
    public DateTimeOffset SavedAt { get; set; }
}

/// <summary>One search a signed-in user made. Personal data: kept 12 months, last 50, erased with the account.</summary>
public sealed class SearchHistoryEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public List<string> NoteIds { get; set; } = [];
    public string Preference { get; set; } = "both";
    public List<string> ResultIds { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>How many searches a user made on one UTC day (the month is the sum of its days).</summary>
public sealed class UsageCounter
{
    public Guid UserId { get; set; }
    public DateOnly Day { get; set; }
    public int Count { get; set; }
}

/// <summary>Searches by visitors without an account, per pseudonymous key and day. Rows live two days.</summary>
public sealed class AnonymousUsage
{
    public string Key { get; set; } = "";
    public DateOnly Day { get; set; }
    public int Count { get; set; }
}

/// <summary>
/// What a user told us they like (F4). Only ids from our own vocabulary, never free text. Paid plans only.
/// Personal data: exported with the account data and erased with the account or on request.
/// </summary>
public sealed class TasteProfile
{
    public Guid UserId { get; set; }
    public List<string> LikedNotes { get; set; } = [];
    public List<string> AvoidedNotes { get; set; } = [];
    public List<string> LikedFamilies { get; set; } = [];
    public string? Strength { get; set; }
    public List<string> Seasons { get; set; } = [];
    /// <summary>The five option ids of the last quiz, so it can be shown again prefilled. Empty when no quiz was taken.</summary>
    public List<string> QuizAnswers { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}
