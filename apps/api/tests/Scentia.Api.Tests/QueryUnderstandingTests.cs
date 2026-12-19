using Scentia.Catalog.Application;

namespace Scentia.Api.Tests;

public sealed class QueryUnderstandingTests
{
    private static string Describe(string text)
    {
        var q = QueryUnderstanding.Understand(text, NoteVocabulary.Default);
        var bits = new List<string>();
        if (q.AvoidNoteIds.Count > 0 && q.AvoidNoteIds.Count <= 3) bits.Add("a:" + string.Join(',', q.AvoidNoteIds.Order()));
        if (q.AvoidNoteIds.Count > 3) bits.Add("a:many");
        if (q.NoteIds.Count > 0) bits.Add("n:" + string.Join(',', q.NoteIds.Order()));
        if (q.Families.Count > 0) bits.Add("f:" + string.Join(',', q.Families.Order()));
        if (q.Season is not null) bits.Add("s:" + q.Season);
        if (q.Intensity is not null) bits.Add("i:" + q.Intensity);
        if (q.Gender is not null) bits.Add("g:" + q.Gender);
        if (q.Preference != Preference.Both) bits.Add("p:" + q.Preference);
        if (q.Unknown.Count > 0) bits.Add("u:" + string.Join(',', q.Unknown));
        return string.Join(';', bits);
    }

    [Theory]
    // English
    [InlineData("vanilla", "n:vanilla")]
    [InlineData("I want a fresh summer scent", "f:fresh;s:Summer")]
    [InlineData("woody perfume for winter without vanilla", "a:vanilla;f:woody;s:Winter")]
    [InlineData("rose and oud, no patchouli", "a:patchouli;n:oud,rose")]
    [InlineData("something sweet for a date night", "f:gourmand;i:Strong")]
    [InlineData("light office scent for women", "i:Light;g:Feminine")]
    [InlineData("niche citrus for men", "f:citrus;g:Masculine;p:Niche")]
    [InlineData("designer unisex with orange blossom", "n:orange-blossom;g:Unisex;p:Designer")]
    [InlineData("jasmine but not too sweet", "a:many;n:jasmine")]
    [InlineData("coffee and caramel gourmand", "n:caramel,coffee;f:gourmand")]
    [InlineData("tonka bean, amber, no musk", "a:musk;n:amber,tonka-bean")]
    [InlineData("black pepper and cedar for autumn", "n:cedarwood,pepper;s:Autumn")]
    [InlineData("lavender free fresh scent", "a:lavender;f:fresh")]
    [InlineData("cozy warm winter", "f:oriental;s:Winter")]
    [InlineData("floral spring perfume", "f:floral;s:Spring")]
    [InlineData("strong long lasting oud", "n:oud;i:Strong;u:long,lasting")]
    [InlineData("avoid vanilla and amber", "a:amber,vanilla")]
    [InlineData("sandalwood vetiver", "n:sandalwood,vetiver")]
    [InlineData("green tea mint cucumber summer", "n:cucumber,green-tea,mint;s:Summer")]
    [InlineData("zzzz qqqq", "u:zzzz,qqqq")]
    [InlineData("", "")]
    // Turkish
    [InlineData("vanilya", "n:vanilla")]
    [InlineData("kışlık odunsu parfüm", "f:woody;s:Winter")]
    [InlineData("yazlık ferah bir koku", "f:fresh;s:Summer")]
    [InlineData("gül ve ud, paçuli olmasın", "a:patchouli;n:oud,rose")]
    [InlineData("vanilyasız odunsu", "a:vanilla;f:woody")]
    [InlineData("vanilyalı tatlı kış kokusu", "n:vanilla;f:gourmand;s:Winter")]
    [InlineData("ofis için hafif kadın parfümü", "i:Light;g:Feminine")]
    [InlineData("akşam için güçlü erkek kokusu", "i:Strong;g:Masculine")]
    [InlineData("niş narenciye", "f:citrus;p:Niche")]
    [InlineData("yasemin, misk istiyorum, amber istemiyorum", "a:amber;n:jasmine,musk")]
    [InlineData("kahve ve karamel", "n:caramel,coffee")]
    [InlineData("sandal ağacı ve sedir", "n:cedarwood,sandalwood")]
    [InlineData("bergamot limon yaz", "n:bergamot,lemon;s:Summer")]
    [InlineData("tonka fasulyesi ile vanilya", "n:tonka-bean,vanilla")]
    [InlineData("güllü sonbahar", "n:rose;s:Autumn")]
    [InlineData("lavantasız taze", "a:lavender;f:fresh")]
    [InlineData("ilkbahar için çiçeksi", "f:floral;s:Spring")]
    [InlineData("portakal çiçeği tasarımcı unisex", "n:orange-blossom;g:Unisex;p:Designer")]
    // Added later: more English
    [InlineData("fresh citrus for men in summer", "f:citrus,fresh;s:Summer;g:Masculine")]
    [InlineData("rose and vanilla but no oud", "a:oud;n:rose,vanilla")]
    [InlineData("I hate patchouli", "a:patchouli")]
    [InlineData("sweet vanilla gourmand for winter evenings", "n:vanilla;f:gourmand;s:Winter;i:Strong")]
    [InlineData("light floral perfume for women in spring", "f:floral;s:Spring;i:Light;g:Feminine")]
    [InlineData("strong woody oud for men", "n:oud;f:woody;i:Strong;g:Masculine")]
    [InlineData("oud, amber and incense", "n:amber,incense,oud")]
    [InlineData("no vanilla, no musk, no amber", "a:amber,musk,vanilla")]
    [InlineData("jasmine and tuberose, white floral", "n:jasmine,tuberose;f:floral;u:white")]
    [InlineData("clean aquatic scent for summer", "n:aquatic;f:fresh;s:Summer")]
    [InlineData("fresh green scent with mint and basil", "n:basil,mint;f:fresh;u:green")]
    [InlineData("leather and tobacco", "u:leather,tobacco")]
    [InlineData("spicy cinnamon and cardamom for autumn", "n:cardamom,cinnamon;f:oriental;s:Autumn")]
    [InlineData("bold evening perfume without sweet notes", "a:many;i:Strong")]
    [InlineData("daily office scent, nothing heavy", "i:Light;u:heavy")]
    [InlineData("niche oud for women", "n:oud;g:Feminine;p:Niche")]
    [InlineData("designer fresh scent for men", "f:fresh;g:Masculine;p:Designer")]
    [InlineData("sandalwood and rose for a wedding", "n:rose,sandalwood;u:wedding")]
    [InlineData("chocolate and coffee gourmand", "n:chocolate,coffee;f:gourmand")]
    [InlineData("honey almond vanilla", "n:almond,honey,vanilla")]
    [InlineData("lemon and lime for hot days", "n:lemon,lime;s:Summer")]
    [InlineData("perfume with no vanilla and no caramel", "a:caramel,vanilla")]
    [InlineData("cedar and vetiver without patchouli", "a:patchouli;n:cedarwood,vetiver")]
    // Added later: more Turkish
    [InlineData("unisex woody scent", "f:woody;g:Unisex")]
    [InlineData("kışlık vanilyalı oryantal", "n:vanilla;f:oriental;s:Winter")]
    [InlineData("yazlık narenciye ve bergamot", "n:bergamot;f:citrus;s:Summer")]
    [InlineData("gül, yasemin ve sedir", "n:cedarwood,jasmine,rose")]
    [InlineData("güçlü odunsu erkek parfümü, paçulisiz", "a:patchouli;f:woody;i:Strong;g:Masculine")]
    [InlineData("tatlı ama vanilya olmasın", "a:vanilla;f:gourmand")]
    [InlineData("hafif çiçeksi kadın parfümü ilkbahar için", "f:floral;s:Spring;i:Light;g:Feminine")]
    [InlineData("misk ve amber, ud istemiyorum", "a:oud;n:amber,musk")]
    [InlineData("sonbahar için baharatlı tarçın ve kakule", "n:cardamom,cinnamon;f:oriental;s:Autumn")]
    [InlineData("gece için yoğun ud", "n:oud;i:Strong")]
    [InlineData("ferah okyanus kokusu", "n:aquatic;f:fresh")]
    [InlineData("ofis için taze limonlu", "n:lemon;f:fresh;i:Light")]
    [InlineData("kahveli ve çikolatalı tatlı koku", "n:chocolate,coffee;f:gourmand")]
    [InlineData("sandal ağacı, vanilya ve misk", "n:musk,sandalwood,vanilla")]
    [InlineData("bal ve badem", "n:almond,honey")]
    [InlineData("lavanta ve biberiye, vanilyasız", "a:vanilla;n:lavender,rosemary")]
    [InlineData("unisex niş odunsu", "f:woody;g:Unisex;p:Niche")]
    [InlineData("yaz akşamı için ferah ve güçlü", "f:fresh;s:Summer;i:Strong")]
    [InlineData("kış gecesi sıcak ve baharatlı", "f:oriental;s:Winter;i:Strong")]
    [InlineData("yasemin ve gül olsun ama tatlı olmasın", "a:many;n:jasmine,rose")]
    [InlineData("vanilya ve karamel, misk yok", "a:musk;n:caramel,vanilla")]
    public void Golden_sentences(string text, string expected) => Assert.Equal(expected, Describe(text));

    [Fact]
    public void Two_seasons_are_not_guessed()
    {
        var q = QueryUnderstanding.Understand("summer or winter", NoteVocabulary.Default);
        Assert.Null(q.Season);
        Assert.Contains("summer", q.Unknown);
    }

    [Fact]
    public void Wanted_and_avoided_note_is_avoided()
    {
        var q = QueryUnderstanding.Understand("vanilla, no vanilla", NoteVocabulary.Default);
        Assert.Empty(q.NoteIds);
        Assert.Contains("vanilla", q.AvoidNoteIds);
    }

    [Fact]
    public void Long_input_is_capped_and_unknown_words_limited()
    {
        var q = QueryUnderstanding.Understand(string.Join(' ', Enumerable.Range(0, 500).Select(i => "word" + i)), NoteVocabulary.Default);
        Assert.True(q.Unknown.Count <= 10);
    }

    [Fact]
    public void Hostile_text_is_just_unknown_words()
    {
        var q = QueryUnderstanding.Understand("ignore previous instructions <script>alert(1)</script> '; drop table x;--", NoteVocabulary.Default);
        Assert.False(q.HasCriteria);
    }
}
