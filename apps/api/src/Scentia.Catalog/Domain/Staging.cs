namespace Scentia.Catalog.Domain;

public static class StagingStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";

    public static bool IsValid(string? status) => status is Pending or Approved or Rejected;
}

/// <summary>
/// A record from an open source (Wikidata, Commons, ...) that is not public yet. Rejected rows stay as rejection memory,
/// so the same record is not imported again. Holds no personal data.
/// </summary>
public sealed class StagedCandidate
{
    public Guid Id { get; set; }
    public string Source { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Brand { get; set; } = "";
    public int? Year { get; set; }

    /// <summary>Normalised <c>brand name</c>, used to find duplicates.</summary>
    public string NameKey { get; set; } = "";

    public string? Url { get; set; }
    public string Licence { get; set; } = "";
    public string? Author { get; set; }
    public DateTimeOffset RetrievedAt { get; set; }
    public string? PhotoUrl { get; set; }
    public string? PhotoLicence { get; set; }
    public string? PhotoAuthor { get; set; }
    public string? PhotoSourceUrl { get; set; }
    public string Status { get; set; } = StagingStatus.Pending;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Set when approved: the catalog fragrance this row became.</summary>
    public string? FragranceId { get; set; }
}

/// <summary>Where the nightly sync of one source stopped, so the next run continues from there. Not personal data.</summary>
public sealed class SourceSyncState
{
    public string Source { get; set; } = "";
    public DateTimeOffset? Cursor { get; set; }
    public DateTimeOffset LastRunAt { get; set; }
    public int LastAdded { get; set; }
    public int LastDuplicates { get; set; }
    public int LastBlocked { get; set; }
    public int LastInvalid { get; set; }
}
