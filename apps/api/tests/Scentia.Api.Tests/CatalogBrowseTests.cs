using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class CatalogBrowseTests(CatalogFixture api) : IClassFixture<CatalogFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private async Task<string> SeedAsync()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var tag = Guid.NewGuid().ToString("n")[..8];
        var brand = $"maison-{tag}";
        db.Brands.Add(new Brand { Id = brand, Name = $"Maison Çelik {tag}", Status = RecordStatus.Published, CreatedAt = Now, UpdatedAt = Now });
        void Add(string slug, string name, RecordStatus status, string family) => db.FragrancesV2.Add(new FragranceV2
        {
            Id = $"{brand}--{slug}", BrandId = brand, Name = name, Status = status, Family = family, Gender = Gender.Unisex,
            SearchKey = TextNormalizer.Normalize($"Maison Çelik {tag} {name}"), CreatedAt = Now, UpdatedAt = Now,
        });
        Add("gul", "Gül Suyu", RecordStatus.Published, "floral");
        Add("draft", "Taslak Koku", RecordStatus.Draft, "woody");
        Add("gizli", "Gizli Koku", RecordStatus.Hidden, "woody");
        await db.SaveChangesAsync();
        return tag;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Search_is_public_accent_insensitive_and_hides_hidden_records()
    {
        var tag = await SeedAsync();
        var response = await api.Factory.CreateClient().GetAsync($"/api/v1/catalog/search?q=celik%20{tag}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=300", response.Headers.CacheControl!.ToString());
        var items = (await Json(response)).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.DoesNotContain(items, i => i.GetProperty("name").GetString() == "Gizli Koku");
        Assert.True(items.Single(i => i.GetProperty("name").GetString() == "Gül Suyu").GetProperty("reviewed").GetBoolean());
        Assert.False(items.Single(i => i.GetProperty("name").GetString() == "Taslak Koku").GetProperty("reviewed").GetBoolean());
    }

    [Fact]
    public async Task Filters_narrow_the_result()
    {
        var tag = await SeedAsync();
        var items = (await Json(await api.Factory.CreateClient().GetAsync($"/api/v1/catalog/search?q={tag}&family=floral"))).GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
    }

    [Theory]
    [InlineData("/api/v1/catalog/search?page=0")]
    [InlineData("/api/v1/catalog/search?page=201")]
    [InlineData("/api/v1/catalog/search?gender=1")]
    [InlineData("/api/v1/catalog/search?brand=Bad%20Brand")]
    [InlineData("/api/v1/catalog/search?note=a;b")]
    public async Task Bad_input_is_rejected(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Factory.CreateClient().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Search_text_is_capped_and_punctuation_is_never_a_wildcard()
    {
        var tag = await SeedAsync();
        var client = api.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/catalog/search?q=" + new string('a', 101))).StatusCode);
        // Punctuation is removed by normalisation, so "%" and "_" behave like no text at all and can not widen a real search.
        var plain = (await Json(await client.GetAsync($"/api/v1/catalog/search?q={tag}"))).GetProperty("total").GetInt32();
        var withUnderscore = (await Json(await client.GetAsync($"/api/v1/catalog/search?q={tag}_"))).GetProperty("total").GetInt32();
        var withPercent = (await Json(await client.GetAsync($"/api/v1/catalog/search?q={tag}%25"))).GetProperty("total").GetInt32();
        Assert.Equal(2, plain);
        Assert.Equal(plain, withUnderscore);
        Assert.Equal(plain, withPercent);
        Assert.Equal(0, (await Json(await client.GetAsync($"/api/v1/catalog/search?q={tag}zzzz"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Brand_pages_list_visible_fragrances_and_unknown_brands_are_404()
    {
        var tag = await SeedAsync();
        var client = api.Factory.CreateClient();

        var page = await Json(await client.GetAsync($"/api/v1/catalog/brands/maison-{tag}"));
        Assert.Equal(2, page.GetProperty("brand").GetProperty("fragrances").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/catalog/brands/no-such-brand")).StatusCode);
        var list = (await Json(await client.GetAsync("/api/v1/catalog/brands"))).GetProperty("brands").EnumerateArray();
        Assert.Contains(list, b => b.GetProperty("slug").GetString() == $"maison-{tag}");
    }

    [Fact]
    public async Task Sitemap_lists_only_reviewed_records()
    {
        var tag = await SeedAsync();
        var data = await Json(await api.Factory.CreateClient().GetAsync("/api/v1/catalog/sitemap"));
        var ids = data.GetProperty("fragrances").EnumerateArray().Select(f => f.GetProperty("id").GetString()).ToList();

        Assert.Contains($"maison-{tag}--gul", ids);
        Assert.DoesNotContain($"maison-{tag}--draft", ids);
        Assert.DoesNotContain($"maison-{tag}--gizli", ids);
    }
}
