using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Application;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class PilotFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } =
        new Dictionary<string, string?> { ["Pilot:InviteRequired"] = "true", ["Pilot:FeedbackEmail"] = "feedback@example.com" };
}

public sealed class PilotInviteTests(PilotFixture api) : IClassFixture<PilotFixture>
{
    private HttpClient Client => api.Factory.CreateClient();

    private async Task<string> NewCode(int days = 7)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var batch = await scope.ServiceProvider.GetRequiredService<Invitations>().CreateAsync(1, days, "test", CancellationToken.None);
        return batch.Codes.Single();
    }

    private static Task<HttpResponseMessage> Register(HttpClient client, string email, string? code) =>
        client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Pilot Person", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true, inviteCode = code });

    private static string Email() => $"pilot-{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task The_sign_up_page_can_ask_whether_a_code_is_needed()
    {
        var body = await Client.GetFromJsonAsync<JsonElement>("/api/v1/auth/pilot");
        Assert.True(body.GetProperty("inviteRequired").GetBoolean());
        Assert.Equal("feedback@example.com", body.GetProperty("feedbackEmail").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("WRONG-CODE1")]
    [InlineData("<script>alert(1)</script>")]
    public async Task Sign_up_without_a_valid_code_is_refused(string? code) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, Email(), code)).StatusCode);

    [Fact]
    public async Task A_code_works_once_with_or_without_the_dash()
    {
        var code = await NewCode();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(Client, Email(), code.ToLowerInvariant())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, Email(), code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, Email(), code.Replace("-", ""))).StatusCode);
    }

    [Fact]
    public async Task An_expired_code_is_refused()
    {
        var code = await NewCode();
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
            await db.Invitations.ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, Email(), code)).StatusCode);
    }

    [Fact]
    public async Task A_known_address_gets_the_same_answer_as_a_new_one_when_the_code_is_bad()
    {
        var email = Email();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(Client, email, await NewCode())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, email, "AAAAA-AAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(Client, Email(), "AAAAA-AAAAA")).StatusCode);
    }

    [Fact]
    public async Task A_known_address_does_not_use_up_another_code()
    {
        var email = Email();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(Client, email, await NewCode())).StatusCode);
        var spare = await NewCode();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(Client, email, spare)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await Register(Client, Email(), spare)).StatusCode);
    }

    [Fact]
    public async Task Parallel_sign_ups_with_one_code_let_exactly_one_through()
    {
        var code = await NewCode();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Register(Client, Email(), code)));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Accepted));
    }

    [Fact]
    public async Task Only_a_hash_of_the_code_is_stored()
    {
        var code = await NewCode();
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var plain = code.Replace("-", "");
        Assert.DoesNotContain(await db.Invitations.AsNoTracking().Select(i => i.CodeHash).ToListAsync(), h => h.Contains(plain, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Batch_size_and_lifetime_are_capped()
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var batch = await scope.ServiceProvider.GetRequiredService<Invitations>().CreateAsync(5000, 5000, new string('x', 500), CancellationToken.None);
        Assert.Equal(Invitations.MaxBatch, batch.Codes.Count);
        Assert.True(batch.ExpiresAt < DateTimeOffset.UtcNow.AddDays(Invitations.MaxDays + 1));
    }
}

public sealed class OpenSignUpTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Without_the_pilot_setting_no_code_is_needed()
    {
        var client = api.Factory.CreateClient();
        var pilot = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/pilot");
        Assert.False(pilot.GetProperty("inviteRequired").GetBoolean());
        Assert.Equal(JsonValueKind.Null, pilot.GetProperty("feedbackEmail").ValueKind);
        var r = await client.PostAsJsonAsync("/api/v1/auth/register", new { email = $"open-{Guid.NewGuid():N}@example.com", displayName = "Open Person", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
    }
}
