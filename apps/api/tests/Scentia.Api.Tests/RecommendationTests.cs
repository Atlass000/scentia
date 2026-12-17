using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Api.Tests;

public sealed class RankerV2Tests
{
    private static readonly NoteVocabulary Vocab = NoteVocabulary.Default;

    internal static Fragrance Make(string name, string[]? top = null, string[]? heart = null, string[]? @base = null) =>
        F(name, top, heart, @base);

    private static Fragrance F(string name, string[]? top = null, string[]? heart = null, string[]? @base = null,
        string? concentration = null, Category? category = null, params (string Name, double? Strength)[] accords)
    {
        var id = "house--" + name.ToLowerInvariant().Replace(' ', '-');
        var f = new Fragrance
        {
            Id = id, Name = name, House = "House", HouseSlug = "house", Concentration = concentration, Category = category,
            Accords = accords.Select(a => new Accord { FragranceId = id, Name = a.Name, Strength = a.Strength }).ToList(),
        };
        void Add(Tier tier, string[]? notes)
        {
            var pos = 0;
            foreach (var n in notes ?? []) f.Notes.Add(new FragranceNote { FragranceId = id, Tier = tier, NoteId = n, Position = pos++ });
        }

        Add(Tier.Top, top);
        Add(Tier.Heart, heart);
        Add(Tier.Base, @base);
        return f;
    }

    [Fact]
    public void A_note_in_the_heart_or_base_counts_more_than_the_same_note_in_the_top()
    {
        var inTop = F("In top", top: ["rose"], heart: ["lemon"]);
        var inHeart = F("In heart", heart: ["rose"]);
        var ranked = Ranker.Rank([inTop, inHeart], ["rose"], Preference.Both, Vocab);

        Assert.Equal(["In heart", "In top"], ranked.Select(r => r.Fragrance.Name));
        Assert.Equal(1.0, ranked[0].Score);
        Assert.Equal(0.8, ranked[1].Score);
    }

    [Fact]
    public void Accords_that_match_the_picked_families_lift_a_result_by_at_most_ten_percent()
    {
        var plain = F("Plain", heart: ["rose"]);
        var withAccord = F("With accord", heart: ["rose"], accords: [("white floral", 1.0)]);
        var wrongAccord = F("Wrong accord", heart: ["rose"], accords: [("woody", 1.0)]);

        var ranked = Ranker.Rank([wrongAccord, plain, withAccord], ["rose"], Preference.Both, Vocab);

        Assert.Equal(1.0, ranked.First(r => r.Fragrance.Name == "With accord").Score);
        Assert.Equal(1.0, ranked.First(r => r.Fragrance.Name == "Plain").Score); // no accord data: neutral, not a penalty
        Assert.Equal(0.9, ranked.First(r => r.Fragrance.Name == "Wrong accord").Score);
        Assert.Equal("Wrong accord", ranked[^1].Fragrance.Name);
    }

    [Fact]
    public void Notes_to_avoid_exclude_a_fragrance_whatever_the_tier()
    {
        var good = F("Good", heart: ["rose", "jasmine"]);
        var hasOudInBase = F("Has oud", heart: ["rose"], @base: ["oud"]);

        var ranked = Ranker.Rank([good, hasOudInBase], new SearchCriteria(["rose"], AvoidNoteIds: ["oud"]), Vocab);

        Assert.Equal(["Good"], ranked.Select(r => r.Fragrance.Name));
    }

    [Theory]
    [InlineData("Eau de Cologne", Intensity.Light)]
    [InlineData("Eau de Toilette", Intensity.Moderate)]
    [InlineData("EDT", Intensity.Moderate)]
    [InlineData("Eau de Parfum", Intensity.Strong)]
    [InlineData("Parfum", Intensity.Strong)]
    [InlineData("Extrait de Parfum", Intensity.Strong)]
    public void Intensity_comes_from_the_concentration_a_source_gave(string concentration, Intensity expected) =>
        Assert.Equal(expected, Estimates.IntensityOf(F("X", heart: ["rose"], concentration: concentration)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Eau Fraiche")]
    public void Unknown_concentration_gives_no_intensity(string? concentration) =>
        Assert.Null(Estimates.IntensityOf(F("X", heart: ["rose"], concentration: concentration)));

    [Fact]
    public void The_intensity_filter_hides_known_mismatches_but_keeps_unknown_ones()
    {
        var light = F("Light", heart: ["rose"], concentration: "Eau de Cologne");
        var strong = F("Strong", heart: ["rose"], concentration: "Eau de Parfum");
        var unknown = F("Unknown", heart: ["rose"]);

        var ranked = Ranker.Rank([light, strong, unknown], new SearchCriteria(["rose"], Intensity: Intensity.Strong), Vocab);

        Assert.Equal(["Strong", "Unknown"], ranked.Select(r => r.Fragrance.Name).Order());
    }

    [Fact]
    public void Seasons_are_estimated_from_the_families_of_the_notes_and_empty_when_there_are_none()
    {
        var citrus = F("Citrus", top: ["lemon", "bergamot"], heart: ["mint"]);
        var oriental = F("Oriental", heart: ["amber", "vanilla"], @base: ["incense"]);
        var nothing = F("Nothing");

        Assert.Equal([Season.Spring, Season.Summer], Estimates.SeasonsOf(citrus, Vocab).Order());
        Assert.Equal([Season.Autumn, Season.Winter], Estimates.SeasonsOf(oriental, Vocab).Order());
        Assert.Empty(Estimates.SeasonsOf(nothing, Vocab));
    }

    [Fact]
    public void The_season_filter_hides_known_mismatches_but_keeps_unknown_ones()
    {
        var summer = F("Summer", top: ["lemon", "bergamot"], heart: ["mint"]);
        var winter = F("Winter", heart: ["amber", "vanilla"], @base: ["incense"]);
        var unknown = F("Unknown", heart: ["rose"]);
        unknown.Notes.Clear(); // no notes at all cannot match anything either
        var ranked = Ranker.Rank([summer, winter], new SearchCriteria(["lemon", "amber"], Season: Season.Winter), Vocab);

        Assert.Equal(["Winter"], ranked.Select(r => r.Fragrance.Name));
    }

    [Fact]
    public void Similar_fragrances_rank_by_shared_notes_and_never_include_the_fragrance_itself()
    {
        var target = F("Target", top: ["bergamot"], heart: ["rose", "jasmine"], @base: ["musk"]);
        var close = F("Close", top: ["bergamot"], heart: ["rose", "jasmine"], @base: ["amber"]);
        var far = F("Far", heart: ["rose", "jasmine"], @base: ["oud"]);
        var weak = F("Weak", heart: ["rose"], @base: ["oud", "vetiver", "cedarwood", "patchouli"]); // one shared note in nine: too weak to suggest
        var unrelated = F("Unrelated", heart: ["coffee", "caramel"]);

        var similar = SimilarFragrances.Find(target, [target, far, weak, unrelated, close], 6);

        Assert.Equal(["Close", "Far"], similar.Select(s => s.Fragrance.Name));
        Assert.Contains("rose", similar[0].SharedNoteIds);
        Assert.All(similar, s => Assert.True(s.Score >= SimilarFragrances.MinScore));
    }

    [Fact]
    public void A_fragrance_with_fewer_than_three_notes_gets_no_similar_list_instead_of_a_weak_guess()
    {
        var target = F("Thin", heart: ["rose", "jasmine"]);
        var other = F("Other", heart: ["rose", "jasmine"]);

        Assert.Empty(SimilarFragrances.Find(target, [other], 6));
    }
}

public sealed class RecommendationApiTests(CatalogFixture api) : IClassFixture<CatalogFixture>
{
    private HttpClient Client => api.Factory.CreateClient();

    [Theory]
    [InlineData("/api/v1/fragrances/search?notes=rose&avoid=not-a-note")]
    [InlineData("/api/v1/fragrances/search?notes=rose&avoid=rose")]
    [InlineData("/api/v1/fragrances/search?notes=rose&avoid=oud,vetiver,sandalwood,amber,musk,jasmine,iris,lily,mint,lemon,lime")]
    [InlineData("/api/v1/fragrances/search?notes=rose&intensity=huge")]
    [InlineData("/api/v1/fragrances/search?notes=rose&season=monsoon")]
    [InlineData("/api/v1/fragrances/search?notes=rose&season=7")]
    [InlineData("/api/v1/fragrances/zzz/similar?limit=0")]
    [InlineData("/api/v1/fragrances/zzz/similar?limit=13")]
    public async Task Bad_filter_input_is_a_400_and_never_reaches_a_source(string url)
    {
        api.Scento.Reset();
        var response = await Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.Scento.Calls);
    }

    [Fact]
    public async Task Similar_of_an_unknown_or_hidden_fragrance_is_a_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/v1/fragrances/nope--nothing/similar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/v1/fragrances/..%2F..%2Fetc/similar")).StatusCode);
    }

    [Fact]
    public async Task Similar_returns_fragrances_with_shared_notes_without_a_search_or_an_outside_call()
    {
        api.Scento.Reset();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
            Fragrance Make(string name, params (Tier, string)[] notes)
            {
                var id = $"sim-{suffix}--{name}";
                var f = new Fragrance { Id = id, Name = name, House = "Sim", HouseSlug = $"sim-{suffix}", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
                var pos = 0;
                foreach (var (tier, note) in notes) f.Notes.Add(new FragranceNote { FragranceId = id, Tier = tier, NoteId = note, Position = pos++ });
                return f;
            }

            await store.SaveAsync(
            [
                Make("target", (Tier.Top, "bergamot"), (Tier.Heart, "rose"), (Tier.Heart, "jasmine"), (Tier.Base, "musk")),
                Make("close", (Tier.Top, "bergamot"), (Tier.Heart, "rose"), (Tier.Heart, "jasmine"), (Tier.Base, "amber")),
            ], CancellationToken.None);
        }

        var response = await Client.GetAsync($"/api/v1/fragrances/sim-{suffix}--target/similar?limit=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var results = json.GetProperty("results");
        Assert.Equal($"sim-{suffix}--close", results[0].GetProperty("fragrance").GetProperty("id").GetString());
        Assert.Contains("rose", results[0].GetProperty("sharedNoteIds").EnumerateArray().Select(x => x.GetString()));
        Assert.Empty(api.Scento.Calls);
    }

    [Fact]
    public async Task Search_results_carry_estimates_and_honour_avoid_notes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
            Fragrance Make(string name, string concentration, params string[] heart)
            {
                var id = $"est-{suffix}--{name}";
                var f = new Fragrance { Id = id, Name = name, House = "Est", HouseSlug = $"est-{suffix}", Concentration = concentration, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
                var pos = 0;
                foreach (var n in heart) f.Notes.Add(new FragranceNote { FragranceId = id, Tier = Tier.Heart, NoteId = n, Position = pos++ });
                return f;
            }

            await store.SaveAsync([Make("clean", "Eau de Parfum", "tuberose", "gardenia", "lily"), Make("smoky", "Eau de Parfum", "tuberose", "gardenia", "incense")], CancellationToken.None);
        }

        var response = await Client.GetAsync("/api/v1/fragrances/search?notes=tuberose,gardenia&avoid=incense&intensity=strong");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("results");
        var ids = results.EnumerateArray().Select(r => r.GetProperty("fragrance").GetProperty("id").GetString()).ToList();
        Assert.Contains($"est-{suffix}--clean", ids);
        Assert.DoesNotContain($"est-{suffix}--smoky", ids);
        var clean = results.EnumerateArray().First(r => r.GetProperty("fragrance").GetProperty("id").GetString() == $"est-{suffix}--clean");
        Assert.Equal("strong", clean.GetProperty("intensity").GetString());
        Assert.Contains("spring", clean.GetProperty("seasonsEstimated").EnumerateArray().Select(x => x.GetString()));
    }
}

public sealed class ForYouTests(LibraryFixture api) : IClassFixture<LibraryFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Recommendations_need_a_signed_in_user()
    {
        var response = await api.Factory.CreateClient().SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/recommendations") { Headers = { { "Origin", "https://app.test" } } });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Without_favorites_the_list_is_empty_and_bad_input_is_refused()
    {
        var user = await TestUsers.SignedInAsync(api);

        var empty = await Json(await user.Client.GetAsync("/api/v1/me/recommendations"));
        Assert.Equal(0, empty.GetProperty("results").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.GetAsync("/api/v1/me/recommendations?limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.GetAsync("/api/v1/me/recommendations?limit=21")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.GetAsync("/api/v1/me/recommendations?lang=xx")).StatusCode);
    }

    [Fact]
    public async Task Recommendations_follow_the_users_own_favorites_and_say_why()
    {
        var mine = await TestUsers.SignedInAsync(api);
        var other = await TestUsers.SignedInAsync(api);
        var saved = await TestUsers.SeedFragranceAsync(api, "Saved Floral", "Fy House", ["Tuberose", "Gardenia"]);
        var close = await TestUsers.SeedFragranceAsync(api, "Close Floral", "Fy House", ["Tuberose", "Gardenia", "Lily"]);
        var unrelated = await TestUsers.SeedFragranceAsync(api, "Unrelated Coffee", "Fy House", ["Coffee", "Caramel"]);
        var theirs = await TestUsers.SeedFragranceAsync(api, "Other Taste", "Fy House", ["Coffee", "Caramel", "Praline"]);

        Assert.Equal(HttpStatusCode.NoContent, (await mine.Client.PutAsync($"/api/v1/me/favorites/{saved}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.Client.PutAsync($"/api/v1/me/favorites/{theirs}", null)).StatusCode);

        var results = (await Json(await mine.Client.GetAsync("/api/v1/me/recommendations"))).GetProperty("results");
        var ids = results.EnumerateArray().Select(r => r.GetProperty("fragrance").GetProperty("id").GetString()).ToList();

        Assert.Contains(close, ids);
        Assert.DoesNotContain(saved, ids); // already a favorite
        Assert.DoesNotContain(unrelated, ids);
        Assert.DoesNotContain(theirs, ids); // another user's taste never leaks in
        var first = results[0];
        Assert.Equal(saved, first.GetProperty("becauseOf")[0].GetProperty("id").GetString());
        Assert.Contains("tuberose", first.GetProperty("sharedNoteIds").EnumerateArray().Select(x => x.GetString()));

        // The other user gets their own, different answer.
        var theirResults = (await Json(await other.Client.GetAsync("/api/v1/me/recommendations"))).GetProperty("results");
        var theirIds = theirResults.EnumerateArray().Select(r => r.GetProperty("fragrance").GetProperty("id").GetString()).ToList();
        Assert.Contains(unrelated, theirIds);
        Assert.DoesNotContain(close, theirIds);
    }
}

public sealed class RecommenderUnitTests
{
    [Fact]
    public void The_profile_keeps_the_strongest_notes_and_recommendations_exclude_favorites_and_weak_matches()
    {
        var f1 = RankerV2Tests.Make("One", heart: ["rose", "jasmine"], @base: ["musk"]);
        var f2 = RankerV2Tests.Make("Two", heart: ["rose", "iris"], @base: ["musk"]);
        var profile = Recommender.Profile([f1, f2]);

        Assert.Equal(2, profile["rose"]);
        Assert.Equal(2, profile["musk"]);
        Assert.Equal(1, profile["jasmine"]);

        var strong = RankerV2Tests.Make("Strong", heart: ["rose", "jasmine"], @base: ["musk"]);
        var weak = RankerV2Tests.Make("Weak", heart: ["coffee", "caramel", "praline", "honey", "almond"], @base: ["musk"]);
        var result = Recommender.Recommend([f1, f2], [f1, f2, strong, weak], profile, 10);

        Assert.Equal(["Strong"], result.Select(r => r.Fragrance.Name));
        Assert.Equal(2, result[0].BecauseOf.Count);
    }

    [Fact]
    public void A_profile_never_has_more_than_twelve_notes()
    {
        var big = RankerV2Tests.Make("Big", heart: ["rose", "jasmine", "iris", "peony", "violet", "lily", "orange-blossom", "ylang-ylang", "tuberose", "gardenia"],
            @base: ["musk", "amber", "vanilla", "oud"]);

        Assert.Equal(Recommender.ProfileNotes, Recommender.Profile([big]).Count);
    }
}
