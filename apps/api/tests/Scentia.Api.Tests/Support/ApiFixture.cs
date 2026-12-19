using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Scentia.Identity.Application;

namespace Scentia.Api.Tests.Support;

/// <summary>
/// Starts the API against a throw-away PostgreSQL database (created from <c>TEST_PG_ADMIN</c>, dropped afterwards)
/// with the e-mail sender replaced by an in-memory capture.
/// </summary>
public class ApiFixture : IAsyncLifetime
{
    private readonly int _authRateLimit;
    private string _adminConnection = string.Empty;
    private string _databaseName = string.Empty;

    protected ApiFixture(int authRateLimit) => _authRateLimit = authRateLimit;

    public ApiFixture() : this(1000)
    {
    }

    protected virtual bool SourcesEnabled => false;

    protected virtual IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>();

    /// <summary>Lets a derived fixture replace services (for example the outside data source).</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    public CapturingMailSender Mail { get; } = new();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _adminConnection = Environment.GetEnvironmentVariable("TEST_PG_ADMIN")
            ?? throw new InvalidOperationException(
                "Set TEST_PG_ADMIN to a PostgreSQL connection string with permission to create databases.");
        _databaseName = $"scentia_test_{Guid.NewGuid():N}";

        await using (var admin = new NpgsqlConnection(_adminConnection))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(_adminConnection) { Database = _databaseName }.ConnectionString;
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connection,
                ["Database:MigrateOnStartup"] = "true",
                ["Web:BaseUrl"] = "https://app.test",
                ["Retention:Enabled"] = "false",
                ["Feeds:Enabled"] = "false",
                // Most tests sign in with a password only; TwoFactorTests turn the requirement on for their own host.
                ["Security:TwoFactor:Required"] = "false",
                // No test may reach the real breach service; BreachedPasswordTests use a fake checker.
                ["Security:BreachCheck:Enabled"] = "false",
                // Same for the sign-up human check; HumanCheckTests turn it on with a fake verifier.
                ["Security:HumanCheck:Enabled"] = "false",
                ["RateLimit:AuthPerMinute"] = _authRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RateLimit:PublicPerMinute"] = _authRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RateLimit:SearchPerMinute"] = _authRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RateLimit:AdminPerMinute"] = "100000",
                ["RateLimit:MePerMinute"] = _authRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                // Existing tests search a lot from one address; the limit tests use their own fixture.
                ["Library:AnonymousDailySearches"] = "100000",
                ["Library:AnonymousMonthlySearches"] = "100000",
                ["Library:FreeDailySearches"] = "100000",
                ["Library:FreeMonthlySearches"] = "100000",
                ["Sources:Scento:MinIntervalMs"] = "0",
                // No test may reach the real network: only a fixture that installs a fake source turns this on.
                ["Sources:Scento:Enabled"] = SourcesEnabled ? "true" : "false",
            }).AddInMemoryCollection(ExtraConfiguration));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IMailSender>();
                services.AddSingleton<IMailSender>(Mail);
                ConfigureTestServices(services);
            });
        });
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnection);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>Same as <see cref="ApiFixture"/> but with a very low auth rate limit.</summary>
public sealed class RateLimitedApiFixture() : ApiFixture(3);
