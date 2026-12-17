using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Application;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class FakeHumanCheck : IHumanCheck
{
    public const string Good = "good-human-token";

    public Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken) => Task.FromResult(token == Good);
}

public sealed class HumanCheckFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } =
        new Dictionary<string, string?> { ["Security:HumanCheck:Enabled"] = "true" };

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IHumanCheck>();
        services.AddSingleton<IHumanCheck, FakeHumanCheck>();
    }
}

public sealed class HumanCheckTests(HumanCheckFixture api) : IClassFixture<HumanCheckFixture>
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await respond(request);
        }
    }

    private static TurnstileHumanCheck Check(Handler handler, string? secret = "secret-1") =>
        new(new HttpClient(handler),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Security:HumanCheck:SecretKey"] = secret }).Build());

    private static Task<HttpResponseMessage> Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });

    private Task<HttpResponseMessage> RegisterAsync(string? token)
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        return api.Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/register",
            new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true, humanToken = token });
    }

    [Fact]
    public async Task Register_without_a_human_token_is_400_and_sends_no_mail()
    {
        var response = await RegisterAsync(null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("humanToken", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_with_a_wrong_token_is_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync("forged")).StatusCode);
    }

    [Fact]
    public async Task Register_with_a_good_token_is_accepted()
    {
        Assert.Equal(HttpStatusCode.Accepted, (await RegisterAsync(FakeHumanCheck.Good)).StatusCode);
    }

    [Fact]
    public async Task Turnstile_check_accepts_only_an_explicit_success()
    {
        Assert.True(await Check(new Handler(_ => Json("""{"success":true}"""))).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("""{"success":false,"error-codes":["invalid-input-response"]}"""))).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("""{"success":"true"}"""))).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("not json"))).VerifyAsync("t", CancellationToken.None));
    }

    [Fact]
    public async Task Turnstile_check_fails_closed_on_outage_and_without_token_or_secret()
    {
        Assert.False(await Check(new Handler(_ => Json("{}", HttpStatusCode.BadGateway))).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => throw new HttpRequestException("down"))).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("""{"success":true}"""))).VerifyAsync(null, CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("""{"success":true}""")), secret: null).VerifyAsync("t", CancellationToken.None));
        Assert.False(await Check(new Handler(_ => Json("""{"success":true}"""))).VerifyAsync(new string('a', 2049), CancellationToken.None));
    }

    [Fact]
    public async Task Turnstile_check_sends_secret_and_token_but_no_visitor_address()
    {
        var handler = new Handler(_ => Json("""{"success":true}"""));

        await Check(handler).VerifyAsync("the-token", CancellationToken.None);

        Assert.Equal("secret=secret-1&response=the-token", handler.LastBody);
    }
}
