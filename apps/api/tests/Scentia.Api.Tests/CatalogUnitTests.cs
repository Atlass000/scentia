using System.Text.Json;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure.Sources;

namespace Scentia.Api.Tests;

public sealed class CatalogUnitTests
{
    private static readonly NoteVocabulary Vocab = NoteVocabulary.Default;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Crème Brûlée", "creme brulee")]
    [InlineData("ÇİĞDEM ışık", "cigdem isik")]
    [InlineData("Dolce & Gabbana", "dolce and gabbana")]
    [InlineData("  Oud   Wood!! ", "oud wood")]
    [InlineData("Œuvre Straße", "oeuvre strasse")]
    [InlineData("", "")]
    public void Normalize_folds_accents_case_and_punctuation(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Fact]
    public void Clean_strips_control_characters_and_caps_length()
    {
        Assert.Equal("a b", TextNormalizer.Clean("a\u0000\n\tb‮".Replace("‮", ""), 50));
        Assert.Equal("abc", TextNormalizer.Clean("abcdef", 3));
        Assert.Null(TextNormalizer.Clean("  \n ", 10));
    }

    [Theory]
    [InlineData("Rose", "rose")]
    [InlineData("Agarwood (Oud)", "oud")]
    [InlineData("Bulgarian Rose Absolute", "rose")]
    [InlineData("Gül", "rose")]
    [InlineData("Unobtainium", null)]
    [InlineData("Sandal wood notes", null)]
    [InlineData("Vanilla notes", "vanilla")]
    [InlineData("Tonka Beans", "tonka-bean")]
    public void Vocabulary_maps_names_from_any_source(string name, string? expected) =>
        Assert.Equal(expected, Vocab.IdFor(name));

    [Fact]
    public void Vocabulary_knows_turkish_names()
    {
        Assert.Equal("rose", Vocab.IdFor(Vocab.Find("rose")!.Tr));
        Assert.All(Vocab.Notes, n => Assert.Contains(n.Family, Vocab.Families.Select(f => f.Id)));
    }

    [Fact]
    public void Ids_drop_a_redundant_house_prefix_and_resolve_aliases()
    {
        Assert.Equal("tom-ford--oud-wood", FragranceFactory.IdFor("TF", "Tom Ford Oud Wood"));
        Assert.Equal("dior--dior-homme", FragranceFactory.IdFor("Christian Dior", "Dior Homme"));
    }

    private static RawFragrance Raw(string name = "Oud Wood", string house = "Tom Ford", string[]? top = null, string[]? heart = null, string[]? @base = null, string[]? untiered = null) =>
        new()
        {
            Source = "scento", SourceId = "x", Name = name, House = house,
            Top = top ?? [], Heart = heart ?? [], Base = @base ?? [], Untiered = untiered ?? [],
        };

    [Fact]
    public void Unknown_notes_are_kept_aside_not_dropped_or_invented()
    {
        var f = FragranceFactory.ToFragrance(Raw(top: ["Rosewood", "Unobtainium"], heart: ["Oud"]), Vocab, Now)!;

        Assert.Equal(["rosewood", "oud"], f.NoteIds);
        Assert.Equal(["Unobtainium"], f.UnmappedNotes);
        Assert.Null(f.Year);
        Assert.Null(f.Description);
    }

    [Fact]
    public void Records_without_a_usable_name_or_house_get_no_id()
    {
        Assert.Null(FragranceFactory.ToFragrance(Raw(name: "!!!"), Vocab, Now));
        Assert.Null(FragranceFactory.ToFragrance(Raw(house: "???"), Vocab, Now));
        Assert.Null(FragranceFactory.ToFragrance(Raw(name: new string('a', 150), house: new string('b', 90)), Vocab, Now));
    }

    [Fact]
    public void Merge_keeps_stored_values_fills_gaps_and_prefers_the_richer_pyramid()
    {
        var stored = FragranceFactory.ToFragrance(Raw(untiered: ["Oud"]), Vocab, Now)!;
        stored.SaveCount = 7;
        stored.Status = FragranceStatus.Hidden;
        var incoming = FragranceFactory.ToFragrance(
            new RawFragrance
            {
                Source = "scento", SourceId = "x", Name = "Oud Wood", House = "Tom Ford", Year = 2007, Description = "from source",
                Top = ["Rosewood"], Heart = ["Oud"], Base = ["Vanilla"],
            }, Vocab, Now.AddDays(1))!;

        var merged = FragranceFactory.Merge(stored, incoming);

        Assert.Equal(7, merged.SaveCount);
        Assert.Equal(FragranceStatus.Hidden, merged.Status);
        Assert.Equal(2007, merged.Year);
        Assert.Equal(["rosewood", "oud", "vanilla"], merged.NoteIds);
        Assert.Single(merged.Sources);
        Assert.Equal(Now, merged.CreatedAt);
    }

    [Fact]
    public void Merge_refuses_different_fragrances()
    {
        var a = FragranceFactory.ToFragrance(Raw(), Vocab, Now)!;
        var b = FragranceFactory.ToFragrance(Raw(name: "Other"), Vocab, Now)!;

        Assert.Throws<InvalidOperationException>(() => FragranceFactory.Merge(a, b));
    }

    [Fact]
    public void Ranker_scores_exact_notes_above_family_matches_and_respects_preference()
    {
        var exact = FragranceFactory.ToFragrance(Raw(name: "Exact", heart: ["Oud", "Rose"]), Vocab, Now)!;
        exact.Category = Category.Niche;
        var family = FragranceFactory.ToFragrance(Raw(name: "Family", heart: ["Sandalwood"]), Vocab, Now)!; // woody, like oud
        family.Category = Category.Designer;
        var none = FragranceFactory.ToFragrance(Raw(name: "None", heart: ["Lemon"]), Vocab, Now)!;

        var all = Ranker.Rank([none, family, exact], ["oud", "rose"], Preference.Both, Vocab);
        Assert.Equal(["Exact", "Family"], all.Select(r => r.Fragrance.Name));
        Assert.Equal(1.0, all[0].Score);
        Assert.Equal(Math.Round(1d / 6, 3), all[1].Score);

        var niche = Ranker.Rank([family, exact], ["oud", "rose"], Preference.Niche, Vocab);
        Assert.Equal(["Exact"], niche.Select(r => r.Fragrance.Name));
    }

    [Fact]
    public void Ranker_never_returns_hidden_records()
    {
        var f = FragranceFactory.ToFragrance(Raw(heart: ["Oud"]), Vocab, Now)!;
        f.Status = FragranceStatus.Hidden;

        Assert.Empty(Ranker.Rank([f], ["oud"], Preference.Both, Vocab));
    }

    [Fact]
    public void Source_queries_start_with_all_notes_then_the_first_two()
    {
        var q = SearchService.SourceQueries(["oud", "rose", "vanilla"]);

        Assert.Equal(3, q.Count);
        Assert.Equal(["Oud", "Rose", "Vanilla"], q[0]);
        Assert.Equal(["Oud"], q[1]);
        Assert.Equal(["Rose"], q[2]);
        Assert.Single(SearchService.SourceQueries(["oud"]));
    }

    private static readonly SourceExtractor Extractor = new("scento", ["scento.com"]);

    private static List<RawFragrance> Extract(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Extractor.ExtractAll(doc.RootElement.Clone());
    }

    [Fact]
    public void Extractor_reads_known_shapes_and_skips_incomplete_records()
    {
        var list = Extract("""{"detail":[{"name":"A","house":{"name":"H"},"slug":"a","notes":"Rose, Oud"},{"name":"No house","slug":"b"},{"house":"H","slug":"c"}]}""");

        var a = Assert.Single(list);
        Assert.Equal("H", a.House);
        Assert.Equal(["Rose", "Oud"], a.Untiered.Concat(a.Top)); // a flat string is untiered
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://www.scento.com/p/a")]
    [InlineData("https://evil.example/p/a")]
    [InlineData("https://www.scento.com.evil.example/p/a")]
    [InlineData("https://user:pw@www.scento.com/p/a")]
    [InlineData("//www.scento.com/p/a")]
    public void Extractor_drops_links_that_are_not_https_on_an_allowed_host(string url)
    {
        var a = Assert.Single(Extract($$"""{"name":"A","house":"H","slug":"a","url":"{{url}}"}"""));

        Assert.Null(a.Url);
    }

    [Fact]
    public void Extractor_keeps_good_links_without_query_or_fragment()
    {
        var a = Assert.Single(Extract("""{"name":"A","house":"H","slug":"a","url":"https://www.scento.com/perfumes/a?utm=1#x"}"""));

        Assert.Equal("https://www.scento.com/perfumes/a", a.Url);
    }

    [Fact]
    public void Extractor_caps_text_and_list_sizes_and_strips_control_characters()
    {
        var notes = string.Join(",", Enumerable.Range(0, 500).Select(i => "n" + i));
        var a = Assert.Single(Extract($$"""{"name":"{{new string('x', 5000)}}\u0000\u0007","house":"H","slug":"a","description":"{{new string('d', 10000)}}","top":"{{notes}}","year":"1999"}"""));

        Assert.Equal(SourceExtractor.MaxName, a.Name.Length);
        Assert.Equal(SourceExtractor.MaxDescription, a.Description!.Length);
        Assert.Equal(SourceExtractor.MaxNotesPerTier, a.Top.Count);
        Assert.Equal(1999, a.Year);
        Assert.DoesNotContain(a.Name, char.IsControl);
    }

    [Theory]
    [InlineData("""{"name":"A","house":"H","slug":"../../etc/passwd"}""")]
    [InlineData("""{"name":"A","house":"H","slug":"a b"}""")]
    [InlineData("""{"name":"A","house":"H","slug":"a?x=1"}""")]
    public void Extractor_rejects_source_ids_that_are_not_url_safe(string json) =>
        Assert.Empty(Extract(json));

    [Fact]
    public void Extractor_survives_deeply_nested_and_wrong_typed_input()
    {
        var deep = string.Concat(Enumerable.Repeat("[", 30)) + string.Concat(Enumerable.Repeat("]", 30));
        Assert.Empty(Extract(deep));
        Assert.Empty(Extract("""{"name":42,"house":["x"],"slug":{"a":1}}"""));
        Assert.Empty(Extract("null"));
        Assert.Empty(Extract("\"just a string\""));
    }

    [Fact]
    public void Extractor_ignores_out_of_range_years_and_unknown_genders()
    {
        var a = Assert.Single(Extract("""{"name":"A","house":"H","slug":"a","year":1066,"gender":"robots"}"""));

        Assert.Null(a.Year);
        Assert.Null(a.Gender);
    }
}
