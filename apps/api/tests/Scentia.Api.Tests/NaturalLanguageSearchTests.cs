using System.Net;
using System.Text.Json;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed class NaturalLanguageSearchTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private async Task<(HttpStatusCode Status, JsonElement Body)> Ask(string q, string lang = "en", string? skip = null)
    {
        var response = await TestUsers.NewClient(api).GetAsync($"/api/v1/catalog/ask?q={Uri.EscapeDataString(q)}&lang={lang}" + (skip is null ? "" : $"&skip={Uri.EscapeDataString(skip)}"));
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement);
    }

    [Fact]
    public async Task A_sentence_finds_catalog_fragrances_without_signing_in()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Ask {Guid.NewGuid():N}", "Ask House", ["Oud", "Rose"]);
        var (status, body) = await Ask("deep oud and rose perfume xyzzy");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(body.GetProperty("results").EnumerateArray(), r => r.GetProperty("fragrance").GetProperty("id").GetString() == id);
        Assert.Equal("partial", body.GetProperty("level").GetString());
        Assert.Contains(body.GetProperty("unknown").EnumerateArray(), u => u.GetString() == "xyzzy");
        Assert.Contains(body.GetProperty("understood").EnumerateArray(), p => p.GetProperty("value").GetString() == "oud");
    }

    [Fact]
    public async Task A_part_the_person_removed_is_left_out_of_the_reading()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Ask {Guid.NewGuid():N}", "Ask House", ["Oud", "Vanilla"]);
        var (_, before) = await Ask("oud without vanilla");
        Assert.Contains(before.GetProperty("understood").EnumerateArray(), p => p.GetProperty("key").GetString() == "-note:vanilla");
        var (_, after) = await Ask("oud without vanilla", skip: "-note:vanilla");
        Assert.DoesNotContain(after.GetProperty("understood").EnumerateArray(), p => p.GetProperty("value").GetString() == "vanilla");
        Assert.Contains(after.GetProperty("results").EnumerateArray(), r => r.GetProperty("fragrance").GetProperty("id").GetString() == id);
    }

    [Fact]
    public async Task Avoided_note_removes_fragrances_that_contain_it()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Ask {Guid.NewGuid():N}", "Ask House", ["Oud", "Vanilla"]);
        var (_, body) = await Ask("oud without vanilla");
        Assert.DoesNotContain(body.GetProperty("results").EnumerateArray(), r => r.GetProperty("fragrance").GetProperty("id").GetString() == id);
    }

    [Fact]
    public async Task Turkish_sentence_gives_turkish_labels()
    {
        var (status, body) = await Ask("gül ve ud, vanilya olmasın", "tr");
        Assert.Equal(HttpStatusCode.OK, status);
        var labels = body.GetProperty("understood").EnumerateArray().Select(p => p.GetProperty("label").GetString()).ToList();
        Assert.Contains("Gül", labels);
        Assert.Contains("Vanilya", labels);
    }

    [Fact]
    public async Task Season_only_asks_for_a_note_instead_of_guessing()
    {
        var (_, body) = await Ask("something for summer");
        Assert.Equal("needs_note", body.GetProperty("level").GetString());
        Assert.Equal(0, body.GetProperty("results").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_question_is_rejected(string q) => Assert.Equal(HttpStatusCode.BadRequest, (await Ask(q)).Status);

    [Fact]
    public async Task Too_long_question_and_bad_language_are_rejected()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask(new string('a', 201))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask("oud", "xx")).Status);
    }

    [Fact]
    public async Task Hostile_text_is_harmless()
    {
        var (status, body) = await Ask("'; drop table catalog.fragrances;-- <script>alert(1)</script>");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("none", body.GetProperty("level").GetString());
    }
}
