using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

/// <summary>One thing the parser understood: what kind it is, the value it maps to, and the words it came from.</summary>
public sealed record UnderstoodPart(string Kind, string Value, bool Negated, string Text);

/// <summary>The structured query a sentence turned into. Unknown holds words we could not use (never the whole sentence).</summary>
public sealed record UnderstoodQuery(
    IReadOnlyList<string> NoteIds,
    IReadOnlyList<string> AvoidNoteIds,
    IReadOnlyList<string> Families,
    Season? Season,
    Intensity? Intensity,
    Gender? Gender,
    Preference Preference,
    IReadOnlyList<UnderstoodPart> Parts,
    IReadOnlyList<string> Unknown)
{
    public bool HasCriteria => NoteIds.Count > 0 || Families.Count > 0 || Season is not null || Intensity is not null || Gender is not null || Preference != Preference.Both;
}

/// <summary>
/// Free, rule-based reading of a short English or Turkish request ("fresh summer scent without vanilla", "kışlık odunsu, vanilya olmasın").
/// It only fills the same structured query the finder already uses; it never invents facts and never calls a model or the network.
/// Words it does not know are reported back instead of guessed.
/// </summary>
public static class QueryUnderstanding
{
    public const int MaxLength = 200;
    private const int MaxUnknown = 10;
    private const int MaxPhrase = 4;

    private static readonly HashSet<string> EnNegators = new() { "no", "not", "without", "avoid", "never", "hate", "dont", "don", "non", "except", "excluding", "minus", "nothing" };
    private static readonly HashSet<string> EnResetters = new() { "but", "with", "plus", "include", "including" };
    private static readonly HashSet<string> TrNegators = new() { "olmasin", "olmayan", "olmasini", "istemiyorum", "istemem", "istemiyorum", "yok", "haric", "disinda", "sevmiyorum", "sevmem", "kacin", "kacinin" };
    private static readonly string[] NegSuffixes = { "siz", "suz" };
    private static readonly string[] TrSuffixes = { "lerin", "larin", "leri", "lari", "li", "lu", "si", "su", "in", "un", "yi", "yu", "ye", "ya", "i", "u", "e", "a", "lik", "luk" };

    private static readonly HashSet<string> Stop = new()
    {
        "a", "an", "the", "i", "me", "my", "want", "need", "looking", "look", "for", "of", "to", "that", "this", "is", "are", "be", "it", "its", "and", "or", "in", "on", "at", "something", "scent", "scents", "perfume", "perfumes", "fragrance", "fragrances", "smell", "smells", "smelling", "like", "with", "please", "some", "very", "really", "quite", "good", "nice", "best", "one", "give", "show", "find", "suggest", "recommend", "something", "also", "too", "any", "notes", "note", "days", "day", "maybe", "feel", "feeling", "type", "kind", "when", "while", "during",
        "bir", "ve", "veya", "ile", "icin", "bana", "benim", "istiyorum", "ariyorum", "arıyorum", "parfum", "parfumler", "parfumu", "parfumum", "kokular", "kokuyu", "koku", "kokusu", "kokulu", "bul", "goster", "oner", "bir", "cok", "biraz", "ama", "fakat", "de", "da", "ki", "gibi", "olsun", "olan", "daha", "en", "guzel", "hos", "lutfen", "bi", "mi", "mu", "ne", "var",
    };

    private static readonly Dictionary<string, (string Kind, string Value)> Words = BuildWords();

    private static Dictionary<string, (string, string)> BuildWords()
    {
        var d = new Dictionary<string, (string, string)>();
        void Add(string kind, string value, params string[] words)
        {
            foreach (var w in words) d[TextNormalizer.Normalize(w)] = (kind, value);
        }

        Add("family", "floral", "floral", "flowery", "flowers", "flower", "ciceksi", "cicek", "cicekli");
        Add("family", "woody", "woody", "woods", "wood", "odunsu", "odun");
        Add("family", "citrus", "citrus", "citrusy", "narenciye", "turuncgil");
        Add("family", "oriental", "oriental", "orientals", "spicy", "warm", "cozy", "baharatli", "sicak", "dogu", "dogulu");
        Add("family", "fresh", "fresh", "clean", "airy", "crisp", "cool", "taze", "ferah", "temiz", "serin");
        Add("family", "gourmand", "gourmand", "sweet", "dessert", "edible", "tatli", "gurme");
        Add("family", "fougere", "fougere", "herbal", "aromatic", "bitkisel", "otsu");
        Add("family", "chypre", "chypre", "sipr");
        Add("family", "oriental", "oryantal");
        Add("note", "aquatic", "okyanus", "ocean");

        Add("season", "winter", "winter", "kis", "kislik", "cold", "chilly", "soguk");
        Add("season", "summer", "summer", "summery", "yaz", "yazlik", "hot");
        Add("season", "spring", "spring", "springtime", "ilkbahar", "bahar", "ilkbaharlik");
        Add("season", "autumn", "autumn", "fall", "sonbahar", "guz", "sonbaharlik");

        Add("intensity", "Light", "light", "subtle", "soft", "discreet", "office", "work", "daily", "everyday", "daytime", "hafif", "ofis", "gunluk", "yumusak");
        Add("intensity", "Moderate", "moderate", "medium", "orta");
        Add("intensity", "Strong", "strong", "intense", "bold", "heavy", "powerful", "evening", "evenings", "night", "nights", "date", "party", "club", "clubbing", "guclu", "yogun", "kalici", "aksam", "gece", "parti", "randevu", "dugun");

        Add("gender", "Feminine", "women", "woman", "womens", "female", "feminine", "lady", "ladies", "girl", "kadin", "kadinlar", "bayan", "kiz", "bayanlar");
        Add("gender", "Masculine", "men", "man", "mens", "male", "masculine", "boy", "erkek", "erkekler", "adam");
        Add("gender", "Unisex", "unisex", "everyone", "herkes", "uniseks");

        Add("preference", "Niche", "niche", "nis", "artisan", "rare", "nadir");
        Add("preference", "Designer", "designer", "mainstream", "tasarimci", "populer", "markali");
        return d;
    }

    /// <summary>Reads <paramref name="text"/> (at most 200 characters are used). <paramref name="lang"/> only decides how unknown words are shown.</summary>
    /// <summary>The key a part is identified by when a person removes it from the understood list: kind:value, with a leading "-" when avoided.</summary>
    public static string PartKey(UnderstoodPart p) => (p.Negated ? "-" : "") + p.Kind + ":" + p.Value;

    public static UnderstoodQuery Understand(string? text, NoteVocabulary vocabulary, IReadOnlyCollection<string>? skip = null)
    {
        var raw = text is null ? "" : (text.Length > MaxLength ? text[..MaxLength] : text);
        var notes = new List<string>();
        var avoid = new List<string>();
        var families = new List<string>();
        var parts = new List<UnderstoodPart>();
        var unknown = new List<string>();
        Season? season = null;
        Intensity? intensity = null;
        Gender? gender = null;
        var preference = Preference.Both;

        foreach (var clauseRaw in SplitClauses(raw))
        {
            var tokens = TextNormalizer.Normalize(clauseRaw).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var negated = false;
            var clauseStart = parts.Count;
            var i = 0;
            while (i < tokens.Length)
            {
                var token = tokens[i];
                if (EnNegators.Contains(token)) { negated = true; i++; continue; }
                // "tatli ama vanilya olmasin": what comes after "but" is judged on its own.
                if (token is "ama" or "fakat") { clauseStart = parts.Count; negated = false; i++; continue; }
                if (EnResetters.Contains(token)) { negated = false; i++; continue; }
                if (token == "free" && i > 0 && parts.Count > clauseStart) { NegateSince(parts, clauseStart); i++; continue; }
                if (TrNegators.Contains(token))
                {
                    NegateSince(parts, clauseStart);
                    clauseStart = parts.Count;
                    i++;
                    continue;
                }

                var matched = TryMatch(tokens, i, vocabulary, out var consumed, out var kind, out var value, out var suffixNegated);
                if (!matched)
                {
                    if (!Stop.Contains(token) && token.Length >= 3 && !EnNegators.Contains(token) && unknown.Count < MaxUnknown && !unknown.Contains(token))
                    {
                        unknown.Add(token);
                    }
                    i++;
                    continue;
                }

                var words = string.Join(' ', tokens.Skip(i).Take(consumed));
                var isNeg = negated || suffixNegated;
                i += consumed;
                switch (kind)
                {
                    case "note":
                        parts.Add(new UnderstoodPart("note", value, isNeg, words));
                        break;
                    case "family":
                        parts.Add(new UnderstoodPart("family", value, isNeg, words));
                        break;
                    case "season" when !isNeg:
                        parts.Add(new UnderstoodPart("season", value, false, words));
                        break;
                    case "intensity" when !isNeg:
                        parts.Add(new UnderstoodPart("intensity", value, false, words));
                        break;
                    case "gender" when !isNeg:
                        parts.Add(new UnderstoodPart("gender", value, false, words));
                        break;
                    case "preference" when !isNeg:
                        parts.Add(new UnderstoodPart("preference", value, false, words));
                        break;
                    default:
                        // A negated season, intensity, gender or preference ("not too strong") is not something the finder can express.
                        if (unknown.Count < MaxUnknown && !unknown.Contains(words)) unknown.Add(words);
                        break;
                }
            }
        }

        if (skip is { Count: > 0 }) parts.RemoveAll(p => skip.Contains(PartKey(p)));

        // Collapse parts into the structured query. Conflicting values (two seasons, "men" and "women") are left out and reported.
        var final = new List<UnderstoodPart>();
        foreach (var p in parts)
        {
            if (final.Any(f => f.Kind == p.Kind && f.Value == p.Value && f.Negated == p.Negated)) continue;
            final.Add(p);
        }

        foreach (var p in final)
        {
            switch (p.Kind)
            {
                case "note" when p.Negated: avoid.Add(p.Value); break;
                case "note": notes.Add(p.Value); break;
                case "family" when p.Negated:
                    avoid.AddRange(vocabulary.Notes.Where(n => n.Family == p.Value).Select(n => n.Id));
                    break;
                case "family": families.Add(p.Value); break;
            }
        }

        season = Single(final, "season", v => Enum.Parse<Season>(v, true), unknown);
        intensity = Single(final, "intensity", v => Enum.Parse<Intensity>(v, true), unknown);
        gender = Single(final, "gender", v => Enum.Parse<Gender>(v, true), unknown);
        var pref = Single(final, "preference", v => Enum.Parse<Preference>(v, true), unknown);
        if (pref is not null) preference = pref.Value;

        // A note that is both wanted and avoided is avoided: the safer reading of a contradictory sentence.
        notes.RemoveAll(n => avoid.Contains(n));
        return new UnderstoodQuery(notes.Distinct().ToList(), avoid.Distinct().ToList(), families.Distinct().ToList(), season, intensity, gender, preference, final, unknown);
    }

    private static T? Single<T>(List<UnderstoodPart> parts, string kind, Func<string, T> parse, List<string> unknown) where T : struct
    {
        var values = parts.Where(p => p.Kind == kind).Select(p => p.Value).Distinct().ToList();
        if (values.Count == 1) return parse(values[0]);
        if (values.Count > 1)
        {
            // Two seasons or two genders in one sentence: do not guess which one was meant.
            parts.RemoveAll(p => p.Kind == kind);
            foreach (var v in values.Take(2)) if (unknown.Count < MaxUnknown) unknown.Add(v.ToLowerInvariant());
        }

        return null;
    }

    private static void NegateSince(List<UnderstoodPart> parts, int start)
    {
        for (var k = start; k < parts.Count; k++)
        {
            if (parts[k].Kind is "note" or "family") parts[k] = parts[k] with { Negated = true };
        }
    }

    private static IEnumerable<string> SplitClauses(string raw)
    {
        var clause = new System.Text.StringBuilder();
        foreach (var c in raw)
        {
            if (c is ',' or ';' or '.' or '!' or '?' or '\n' or '/')
            {
                if (clause.Length > 0) yield return clause.ToString();
                clause.Clear();
            }
            else
            {
                clause.Append(c);
            }
        }

        if (clause.Length > 0) yield return clause.ToString();
    }

    private static bool TryMatch(string[] tokens, int at, NoteVocabulary vocabulary, out int consumed, out string kind, out string value, out bool suffixNegated)
    {
        suffixNegated = false;
        // Longest phrase first, so "orange blossom" wins over "orange".
        for (var len = Math.Min(MaxPhrase, tokens.Length - at); len >= 1; len--)
        {
            var phrase = string.Join(' ', tokens.Skip(at).Take(len));
            var noteId = vocabulary.IdFor(phrase);
            if (noteId is not null) { consumed = len; kind = "note"; value = noteId; return true; }
            if (Words.TryGetValue(phrase, out var w)) { consumed = len; (kind, value) = w; return true; }
        }

        // Turkish endings: "vanilyalı", "güllü", "vanilyasız". Only accepted when the stem is a word we already know.
        var token = tokens[at];
        foreach (var neg in NegSuffixes)
        {
            if (token.EndsWith(neg, StringComparison.Ordinal) && token.Length - neg.Length >= 3 && Lookup(token[..^neg.Length], vocabulary, out kind, out value))
            {
                consumed = 1; suffixNegated = true; return true;
            }
        }

        foreach (var suffix in TrSuffixes)
        {
            if (token.EndsWith(suffix, StringComparison.Ordinal) && token.Length - suffix.Length >= 3 && Lookup(token[..^suffix.Length], vocabulary, out kind, out value))
            {
                consumed = 1; return true;
            }
        }

        consumed = 0; kind = ""; value = "";
        return false;
    }

    private static bool Lookup(string stem, NoteVocabulary vocabulary, out string kind, out string value)
    {
        var id = vocabulary.IdFor(stem);
        if (id is not null) { kind = "note"; value = id; return true; }
        if (Words.TryGetValue(stem, out var w)) { (kind, value) = w; return true; }
        kind = ""; value = "";
        return false;
    }
}
