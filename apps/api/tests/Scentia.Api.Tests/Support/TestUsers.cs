using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Api.Tests.Support;

public sealed record TestUser(HttpClient Client, Guid Id, string Email, string Password);

/// <summary>Registers, confirms and signs in a throw-away user through the real endpoints.</summary>
public static partial class TestUsers
{
    public const string Password = "correct horse battery staple";

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    public static HttpClient NewClient(ApiFixture api)
    {
        var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        client.DefaultRequestHeaders.Add("Origin", "https://app.test");
        return client;
    }

    public static async Task<TestUser> SignedInAsync(ApiFixture api)
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        var client = NewClient(api);
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(api.Mail.SentTo(email).Single().TextBody);
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Password });
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        return new TestUser(client, me.GetProperty("id").GetGuid(), email, Password);
    }

    /// <summary>Puts a published fragrance in the catalog directly (no source, no quota involved).</summary>
    public static async Task<string> SeedFragranceAsync(ApiFixture api, string name = "Seed Scent", string house = "Seed House", string[]? notes = null)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
        var f = FragranceFactory.ToFragrance(
            new RawFragrance { Source = "scento", SourceId = "seed", Name = name, House = house, Heart = notes ?? ["Oud"] },
            NoteVocabulary.Default, DateTimeOffset.UtcNow)!;
        f.Status = FragranceStatus.Published;
        await store.SaveAsync([f], CancellationToken.None);
        return f.Id;
    }
}
