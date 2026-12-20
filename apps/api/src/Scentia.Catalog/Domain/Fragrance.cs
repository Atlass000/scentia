namespace Scentia.Catalog.Domain;

public enum Tier { Top, Heart, Base, Untiered }

public enum Gender { Feminine, Masculine, Unisex }

public enum Category { Niche, Designer }

public enum FragranceStatus { Published, Hidden }

/// <summary>One perfume. Only ever holds what a source gave: a missing field stays missing (AGENTS.md rule 3).</summary>
public sealed class Fragrance
{
    /// <summary><c>house-slug--name-slug</c>.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string House { get; set; } = "";
    public string HouseSlug { get; set; } = "";
    public int? Year { get; set; }
    public string? Concentration { get; set; }
    public Gender? Gender { get; set; }
    public Category? Category { get; set; }
    public string? Family { get; set; }
    public string? Description { get; set; }
    public FragranceStatus Status { get; set; } = FragranceStatus.Published;
    public int SaveCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Open-data photo (F10). All four fields are set together or not at all; the licence and author are shown next to the photo.</summary>
    public string? PhotoUrl { get; set; }
    public string? PhotoLicence { get; set; }
    public string? PhotoAuthor { get; set; }
    public string? PhotoSourceUrl { get; set; }
    public List<string> Perfumers { get; set; } = [];
    /// <summary>Note names a source gave that our vocabulary does not know (yet).</summary>
    public List<string> UnmappedNotes { get; set; } = [];
    public List<FragranceNote> Notes { get; set; } = [];
    public List<Accord> Accords { get; set; } = [];
    public List<SourceRef> Sources { get; set; } = [];

    public IEnumerable<string> NoteIds =>
        Notes.OrderBy(n => n.Tier).ThenBy(n => n.Position).Select(n => n.NoteId).Distinct();

    public IEnumerable<string> NotesOf(Tier tier) =>
        Notes.Where(n => n.Tier == tier).OrderBy(n => n.Position).Select(n => n.NoteId);
}

public sealed class FragranceNote
{
    public string FragranceId { get; set; } = "";
    public Tier Tier { get; set; }
    public string NoteId { get; set; } = "";
    public int Position { get; set; }
}

public sealed class Accord
{
    public string FragranceId { get; set; } = "";
    public string Name { get; set; } = "";
    public double? Strength { get; set; }
}

/// <summary>Where a record's data came from; shown to visitors as attribution.</summary>
public sealed class SourceRef
{
    public string FragranceId { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string? Url { get; set; }
    public string Attribution { get; set; } = "";
    public string License { get; set; } = "";
    public DateTimeOffset FetchedAt { get; set; }
}

/// <summary>Remembers which catalog ids a source returned for a question, so we do not ask again for a while.</summary>
public sealed class SourceCacheEntry
{
    public string Key { get; set; } = "";
    public List<string> CatalogIds { get; set; } = [];
    public DateTimeOffset ExpiresAt { get; set; }
}
