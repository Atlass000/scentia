using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public static class SourceTerms
{
    public const string Scento = "scento";

    public static (string Attribution, string License) Of(string source) => source switch
    {
        Scento => ("Data: Scento (scento.com)", "Scento terms of service — Perfume API"),
        _ => ("Data: " + source, "unknown"),
    };
}

/// <summary>Names, ids and the merge of records from several sources. Pure; unit tested.</summary>
public static class FragranceFactory
{
    public const int MaxIdLength = 200;

    private static readonly Dictionary<string, string> HouseAliases = new()
    {
        ["mfk"] = "Maison Francis Kurkdjian",
        ["maison francis kurkdjian paris"] = "Maison Francis Kurkdjian",
        ["ysl"] = "Yves Saint Laurent",
        ["saint laurent"] = "Yves Saint Laurent",
        ["christian dior"] = "Dior",
        ["pdm"] = "Parfums de Marly",
        ["jo malone"] = "Jo Malone London",
        ["creed boutique"] = "Creed",
        ["armani"] = "Giorgio Armani",
        ["ch"] = "Carolina Herrera",
        ["tf"] = "Tom Ford",
    };

    public static string CanonicalHouse(string house)
    {
        var trimmed = string.Join(' ', house.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return HouseAliases.GetValueOrDefault(TextNormalizer.Normalize(trimmed), trimmed);
    }

    /// <summary>Removes a redundant leading house name ("Tom Ford Oud Wood" becomes "Oud Wood").</summary>
    public static string CleanName(string name, string house)
    {
        var trimmed = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var prefix = house.Trim() + " ";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var rest = trimmed[prefix.Length..].Trim();
            // Keep names where the house word is part of the product name ("Dior Homme").
            if (rest.Split(' ').Length >= 2) return rest;
        }

        return trimmed;
    }

    public static string IdFor(string house, string name)
    {
        var h = CanonicalHouse(house);
        return $"{TextNormalizer.Slugify(h)}--{TextNormalizer.Slugify(CleanName(name, h))}";
    }

    /// <summary>Normalises one source record. Returns null when it cannot be given a safe, stable id.</summary>
    public static Fragrance? ToFragrance(RawFragrance raw, NoteVocabulary vocabulary, DateTimeOffset fetchedAt)
    {
        var house = CanonicalHouse(raw.House);
        var name = CleanName(raw.Name, house);
        var houseSlug = TextNormalizer.Slugify(house);
        var nameSlug = TextNormalizer.Slugify(name);
        if (houseSlug.Length == 0 || nameSlug.Length == 0)
        {
            return null;
        }

        var id = $"{houseSlug}--{nameSlug}";
        if (id.Length > MaxIdLength)
        {
            return null;
        }

        var f = new Fragrance
        {
            Id = id,
            Name = name,
            House = house,
            HouseSlug = houseSlug,
            Year = raw.Year,
            Concentration = raw.Concentration,
            Gender = raw.Gender,
            Category = raw.Category,
            Family = raw.Family,
            Description = raw.Description,
            Perfumers = raw.Perfumers.ToList(),
            CreatedAt = fetchedAt,
            UpdatedAt = fetchedAt,
        };

        var seen = new HashSet<string>();
        var unmapped = new List<string>();
        void AddTier(Tier tier, IEnumerable<string> names)
        {
            var position = 0;
            foreach (var n in names)
            {
                var noteId = vocabulary.IdFor(n);
                if (noteId is null)
                {
                    var trimmed = n.Trim();
                    if (trimmed.Length > 0 && !unmapped.Contains(trimmed)) unmapped.Add(trimmed);
                    continue;
                }

                if (f.Notes.Any(x => x.Tier == tier && x.NoteId == noteId)) continue;
                f.Notes.Add(new FragranceNote { FragranceId = id, Tier = tier, NoteId = noteId, Position = position++ });
                seen.Add(noteId);
            }
        }

        AddTier(Tier.Top, raw.Top);
        AddTier(Tier.Heart, raw.Heart);
        AddTier(Tier.Base, raw.Base);
        AddTier(Tier.Untiered, raw.Untiered);
        f.UnmappedNotes = unmapped;
        f.Accords = raw.Accords
            .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new Accord { FragranceId = id, Name = g.First().Name, Strength = g.First().Strength })
            .ToList();

        var (attribution, license) = SourceTerms.Of(raw.Source);
        f.Sources.Add(new SourceRef
        {
            FragranceId = id,
            Source = raw.Source,
            SourceId = raw.SourceId,
            Url = raw.Url,
            Attribution = attribution,
            License = license,
            FetchedAt = fetchedAt,
        });
        return f;
    }

    private static (int Tiered, int Total) Size(Fragrance f)
    {
        var tiered = f.Notes.Count(n => n.Tier != Tier.Untiered);
        return (tiered, f.Notes.Count);
    }

    /// <summary>True when the incoming pyramid carries more information (tiered notes count most).</summary>
    private static bool Richer(Fragrance existing, Fragrance incoming)
    {
        var a = Size(existing);
        var b = Size(incoming);
        return b.Tiered > a.Tiered || (b.Tiered == a.Tiered && b.Total > a.Total);
    }

    /// <summary>
    /// Combines an incoming record with the stored one. Stored values win, gaps are filled, the richer note pyramid
    /// wins as a whole, sources are unioned. Nothing is invented. Returns a new object.
    /// </summary>
    public static Fragrance Merge(Fragrance? existing, Fragrance incoming)
    {
        if (existing is null) return incoming;
        if (existing.Id != incoming.Id)
        {
            throw new InvalidOperationException($"Cannot merge different fragrances: {existing.Id} vs {incoming.Id}");
        }

        var notesFrom = Richer(existing, incoming) ? incoming : existing;
        var sources = existing.Sources.Select(Copy).ToList();
        foreach (var s in incoming.Sources)
        {
            var i = sources.FindIndex(x => x.Source == s.Source && x.SourceId == s.SourceId);
            if (i >= 0) sources[i] = Copy(s);
            else sources.Add(Copy(s));
        }

        var accords = incoming.Accords.Count > existing.Accords.Count ? incoming.Accords : existing.Accords;
        return new Fragrance
        {
            Id = existing.Id,
            Name = existing.Name,
            House = existing.House,
            HouseSlug = existing.HouseSlug,
            Year = existing.Year ?? incoming.Year,
            Concentration = existing.Concentration ?? incoming.Concentration,
            Gender = existing.Gender ?? incoming.Gender,
            Category = existing.Category ?? incoming.Category,
            Family = existing.Family ?? incoming.Family,
            Description = existing.Description ?? incoming.Description,
            Status = existing.Status,
            SaveCount = existing.SaveCount,
            CreatedAt = existing.CreatedAt,
            UpdatedAt = incoming.UpdatedAt,
            PhotoUrl = existing.PhotoUrl, PhotoLicence = existing.PhotoLicence, PhotoAuthor = existing.PhotoAuthor, PhotoSourceUrl = existing.PhotoSourceUrl,
            Perfumers = (existing.Perfumers.Count > 0 ? existing.Perfumers : incoming.Perfumers).ToList(),
            UnmappedNotes = existing.UnmappedNotes.Union(incoming.UnmappedNotes).ToList(),
            Notes = notesFrom.Notes.Select(n => new FragranceNote { FragranceId = existing.Id, Tier = n.Tier, NoteId = n.NoteId, Position = n.Position }).ToList(),
            Accords = accords.Select(a => new Accord { FragranceId = existing.Id, Name = a.Name, Strength = a.Strength }).ToList(),
            Sources = sources,
        };
    }

    private static SourceRef Copy(SourceRef s) => new()
    {
        FragranceId = s.FragranceId, Source = s.Source, SourceId = s.SourceId, Url = s.Url,
        Attribution = s.Attribution, License = s.License, FetchedAt = s.FetchedAt,
    };
}
