using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scentia.Catalog.Application;

public sealed record NoteDef(string Id, string Family, string En, string Tr, IReadOnlyList<string> Aliases);

public sealed record FamilyDef(string Id, string En, string Tr);

/// <summary>The fixed list of notes users can pick, with names in every supported language and source aliases.</summary>
public sealed partial class NoteVocabulary
{
    public static NoteVocabulary Default { get; } = Load();

    private readonly Dictionary<string, string> _index = new();
    private readonly Dictionary<string, NoteDef> _byId;

    public IReadOnlyList<FamilyDef> Families { get; }
    public IReadOnlyList<NoteDef> Notes { get; }

    private NoteVocabulary(IReadOnlyList<FamilyDef> families, IReadOnlyList<NoteDef> notes)
    {
        Families = families;
        Notes = notes;
        _byId = notes.ToDictionary(n => n.Id);
        foreach (var n in notes)
        {
            foreach (var key in new[] { n.Id.Replace('-', ' '), n.En, n.Tr }.Concat(n.Aliases))
            {
                _index[TextNormalizer.Normalize(key)] = n.Id;
            }
        }
    }

    public bool Contains(string id) => _byId.ContainsKey(id);

    public NoteDef? Find(string id) => _byId.GetValueOrDefault(id);

    public string? FamilyOf(string noteId) => _byId.GetValueOrDefault(noteId)?.Family;

    public string NameOf(string noteId, string lang) =>
        _byId.TryGetValue(noteId, out var n) ? (lang == "tr" ? n.Tr : n.En) : noteId;

    [GeneratedRegex(@"\(([^)]*)\)")]
    private static partial Regex Brackets();

    [GeneratedRegex(@" (notes?|accords?|absolute|essence|oil)$")]
    private static partial Regex Suffix();

    /// <summary>Maps a note name from any source to our note id, or null when we do not know it.</summary>
    public string? IdFor(string name)
    {
        // "Agarwood (Oud)": try the whole name, the part before the brackets, then the part inside.
        var forms = new List<string> { name, Brackets().Replace(name, "") };
        forms.AddRange(Brackets().Matches(name).Select(m => m.Groups[1].Value));
        foreach (var form in forms)
        {
            var key = TextNormalizer.Normalize(form);
            if (key.Length == 0) continue;
            foreach (var candidate in new[] { key, Suffix().Replace(key, ""), key.EndsWith('s') ? key[..^1] : key })
            {
                if (_index.TryGetValue(candidate, out var id)) return id;
            }
        }

        return null;
    }

    private sealed record Raw(List<RawFamily> Families, List<RawNote> Notes);
    private sealed record RawFamily(string Id, string En, string Tr);
    private sealed record RawNote(string Id, string Family, string En, string Tr, List<string>? Aliases);

    private static NoteVocabulary Load()
    {
        using var stream = typeof(NoteVocabulary).GetTypeInfo().Assembly.GetManifestResourceStream("notes.json")
            ?? throw new InvalidOperationException("notes.json is not embedded.");
        var raw = JsonSerializer.Deserialize<Raw>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("notes.json is empty.");
        return new NoteVocabulary(
            raw.Families.Select(f => new FamilyDef(f.Id, f.En, f.Tr)).ToList(),
            raw.Notes.Select(n => new NoteDef(n.Id, n.Family, n.En, n.Tr, n.Aliases ?? [])).ToList());
    }
}
