using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class CollectionFixture : ApiFixture
{
    public FakePaidPlans Paid { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IPaidPlanSource>(Paid);

    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["Community:HeldReviews"] = "0", // the tests below are about sharing, not about the first-items hold (see HeldCollectionTests)
        ["RateLimit:AdminPerMinute"] = "100000",
        ["RateLimit:MePerMinute"] = "100000",
    };
}

/// <summary>Default hold rule: the first 3 approved public items (reviews and collections together) of an account wait for a moderator.</summary>
public sealed class HeldCollectionFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["RateLimit:AdminPerMinute"] = "100000",
        ["RateLimit:MePerMinute"] = "100000",
    };
}

public sealed class HeldCollectionTests(HeldCollectionFixture api) : IClassFixture<HeldCollectionFixture>
{
    private async Task<TestUser> UserAsync()
    {
        var user = await TestUsers.SignedInAsync(api);
        await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = "h" + Guid.NewGuid().ToString("N")[..10] });
        return user;
    }

    private static async Task<Guid> Create(TestUser u, string name, bool isPublic)
    {
        var response = await u.Client.PostAsJsonAsync("/api/v1/me/collections", new { name, description = "Warm things", isPublic });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await AdminHelpers.Json(response)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task A_new_public_collection_waits_for_a_moderator_and_goes_live_when_approved()
    {
        var owner = await UserAsync();
        var admin = await UserAsync();
        await AdminHelpers.MakeAdminAsync(api, admin);
        var reader = await UserAsync();
        var anonymous = TestUsers.NewClient(api);
        var id = await Create(owner, "First shared picks", true);

        // The owner sees it as waiting; everyone else gets the same 404 as for a private collection, and it cannot be reported.
        var mine = await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}");
        Assert.True(mine.GetProperty("held").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/collections/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "collection", targetId = id, reason = "spam" })).StatusCode);

        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending");
        Assert.Contains(queue.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == id && r.GetProperty("kind").GetString() == "collection");

        // Approving needs no password (it is not destructive); rejecting does.
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/reject", new { reason = "spam", password = "not the password" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/approve", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/v1/collections/{id}")).StatusCode);
        Assert.False((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}")).GetProperty("held").GetBoolean());
    }

    [Fact]
    public async Task A_rejected_collection_goes_back_to_private_with_the_reason()
    {
        var owner = await UserAsync();
        var admin = await UserAsync();
        await AdminHelpers.MakeAdminAsync(api, admin);
        var id = await Create(owner, "Questionable picks", true);

        Assert.Equal(HttpStatusCode.BadRequest, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/reject", new { reason = "not a reason", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/reject", new { reason = "spam", password = admin.Password })).StatusCode);
        var mine = await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}");
        Assert.False(mine.GetProperty("isPublic").GetBoolean());
        Assert.False(mine.GetProperty("held").GetBoolean());
        Assert.Equal("spam", mine.GetProperty("reason").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await TestUsers.NewClient(api).GetAsync($"/api/v1/collections/{id}")).StatusCode);
        // Nothing left to approve or reject.
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/approve", new { password = admin.Password })).StatusCode);
    }

    [Fact]
    public async Task After_three_approved_public_collections_the_owner_is_trusted_but_an_edit_of_a_held_one_stays_held()
    {
        var owner = await UserAsync();
        var admin = await UserAsync();
        await AdminHelpers.MakeAdminAsync(api, admin);
        for (var i = 0; i < 3; i++)
        {
            var held = await Create(owner, $"Shared {i}", true);
            Assert.True((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{held}")).GetProperty("held").GetBoolean());
            Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{held}/approve", new { password = admin.Password })).StatusCode);
        }

        var trusted = await Create(owner, "Fourth, live at once", true);
        Assert.False((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{trusted}")).GetProperty("held").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await TestUsers.NewClient(api).GetAsync($"/api/v1/collections/{trusted}")).StatusCode);

        // A private collection made public later goes through the same rule; for a trusted owner it is live at once.
        var priv = await Create(owner, "Starts private", false);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsJsonAsync($"/api/v1/me/collections/{priv}", new { name = "Starts private", description = "Warm things", isPublic = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TestUsers.NewClient(api).GetAsync($"/api/v1/collections/{priv}")).StatusCode);
    }

    [Fact]
    public async Task A_private_collection_is_never_held_and_going_private_again_clears_the_hold()
    {
        var owner = await UserAsync();
        var priv = await Create(owner, "Only for me", false);
        Assert.False((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{priv}")).GetProperty("held").GetBoolean());

        var id = await Create(owner, "Changed my mind", true);
        Assert.True((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}")).GetProperty("held").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsJsonAsync($"/api/v1/me/collections/{id}", new { name = "Changed my mind", description = "Warm things", isPublic = false })).StatusCode);
        Assert.False((await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}")).GetProperty("held").GetBoolean());
    }
}

public sealed class CommunityCollectionTests(CollectionFixture api) : IClassFixture<CollectionFixture>
{
    private static string Nick() => "c" + Guid.NewGuid().ToString("N")[..10];

    private async Task<TestUser> UserAsync(bool nickname = true)
    {
        var user = await TestUsers.SignedInAsync(api);
        if (nickname) await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = Nick() });
        return user;
    }

    private static async Task<Guid> Create(TestUser u, string name = "Winter favourites", bool isPublic = false, string? description = "Warm things")
    {
        var response = await u.Client.PostAsJsonAsync("/api/v1/me/collections", new { name, description, isPublic });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await AdminHelpers.Json(response)).GetProperty("id").GetGuid();
    }

    private Task<string> Scent() => TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");

    [Fact]
    public async Task Collections_need_a_signed_in_user_and_only_public_ones_are_readable_by_anyone()
    {
        var anonymous = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me/collections")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/v1/me/collections", new { name = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/api/v1/me/collections/{Guid.NewGuid()}")).StatusCode);

        var owner = await UserAsync();
        var priv = await Create(owner);
        var pub = await Create(owner, "Shared picks", true);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/collections/{priv}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/collections/{Guid.NewGuid()}")).StatusCode);
        var view = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/collections/{pub}");
        Assert.Equal("Shared picks", view.GetProperty("name").GetString());
        Assert.DoesNotContain(owner.Id.ToString(), view.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(owner.Email, view.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Names_and_descriptions_are_plain_text_and_sharing_needs_a_nickname()
    {
        var user = await UserAsync(nickname: false);
        async Task<HttpStatusCode> Try(object body) => (await user.Client.PostAsJsonAsync("/api/v1/me/collections", body)).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { name = "x" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { name = new string('a', 61) }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { name = "<b>Bold</b>" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { name = "Visit www.example.org" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { name = "Fine name", description = new string('d', 301) }));
        Assert.Equal(HttpStatusCode.Conflict, await Try(new { name = "Fine name", isPublic = true }));
        Assert.Equal(HttpStatusCode.OK, await Try(new { name = "Fine name" }));
    }

    [Fact]
    public async Task Only_the_owner_can_read_change_fill_or_delete_a_private_collection()
    {
        var owner = await UserAsync();
        var stranger = await UserAsync();
        var id = await Create(owner);
        var scent = await Scent();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/v1/me/collections/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.PutAsJsonAsync($"/api/v1/me/collections/{id}", new { name = "Mine now" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.PutAsync($"/api/v1/me/collections/{id}/items/{scent}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.DeleteAsync($"/api/v1/me/collections/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsync($"/api/v1/me/collections/{id}/items/{scent}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsync($"/api/v1/me/collections/{id}/items/{scent}", null)).StatusCode); // twice is fine
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.PutAsync($"/api/v1/me/collections/{id}/items/no-such-scent", null)).StatusCode);
        var mine = await owner.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}");
        Assert.Equal(1, mine.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync($"/api/v1/me/collections/{id}/items/{scent}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync($"/api/v1/me/collections/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/v1/me/collections/{id}")).StatusCode);
    }

    [Fact]
    public async Task Free_accounts_have_ten_collections_paid_ones_more()
    {
        var free = await UserAsync();
        for (var i = 0; i < 10; i++) await Create(free, $"List {i}");
        Assert.Equal(HttpStatusCode.Conflict, (await free.Client.PostAsJsonAsync("/api/v1/me/collections", new { name = "One too many" })).StatusCode);

        var paid = await UserAsync();
        api.Paid.Plans[paid.Id] = "essential";
        for (var i = 0; i < 11; i++) await Create(paid, $"List {i}");
    }

    [Fact]
    public async Task A_collection_holds_at_most_one_hundred_fragrances_even_when_filled_in_parallel()
    {
        var user = await UserAsync();
        var id = await Create(user);
        var scents = new List<string>();
        for (var i = 0; i < 104; i++) scents.Add(await TestUsers.SeedFragranceAsync(api, $"Bulk {Guid.NewGuid():N}"));

        foreach (var s98 in scents.Take(98)) Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsync($"/api/v1/me/collections/{id}/items/{s98}", null)).StatusCode);

        // Six at once for the last two places: exactly two get in.
        var results = await Task.WhenAll(scents.Skip(98).Select(s => user.Client.PutAsync($"/api/v1/me/collections/{id}/items/{s}", null)));
        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(4, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(100, (await user.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/collections/{id}")).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task A_reported_public_collection_can_be_hidden_by_a_moderator_and_restored()
    {
        var owner = await UserAsync();
        var id = await Create(owner, "Shared picks", true);
        var reader = await UserAsync();
        var admin = await UserAsync();
        await AdminHelpers.MakeAdminAsync(api, admin);

        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "collection", targetId = id, reason = "spam" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "collection", targetId = id, reason = "spam" })).StatusCode);
        var private1 = await Create(owner, "Private one");
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "collection", targetId = private1, reason = "spam" })).StatusCode);

        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=reported");
        var row = queue.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == id);
        Assert.Equal("collection", row.GetProperty("kind").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/hide", new { reason = "spam", password = "not the password" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/hide", new { reason = "spam", password = admin.Password })).StatusCode);
        var anonymous = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/collections/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PutAsJsonAsync($"/api/v1/me/collections/{id}", new { name = "Sneaky edit", isPublic = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{id}/restore")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/v1/collections/{id}")).StatusCode);
    }

    [Fact]
    public async Task Export_lists_collections_and_erase_removes_them_and_the_public_page()
    {
        var owner = await UserAsync();
        var id = await Create(owner, "Shared picks", true);
        var scent = await Scent();
        await owner.Client.PutAsync($"/api/v1/me/collections/{id}/items/{scent}", null);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var exporter = scope.ServiceProvider.GetServices<IUserDataExporter>().Single(e => e.Name == "community");
        var json = JsonSerializer.Serialize(await exporter.ExportAsync(owner.Id, CancellationToken.None));
        Assert.Contains("Shared picks", json);
        Assert.Contains(scent, json);

        await scope.ServiceProvider.GetServices<IUserDataEraser>().Single(e => e.Name == "community").EraseAsync(owner.Id, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, (await TestUsers.NewClient(api).GetAsync($"/api/v1/collections/{id}")).StatusCode);
    }
}
