using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Trace;
using Scentia.Api.Tests.Support;
using Sentry;

namespace Scentia.Api.Tests;

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Capture(CapturingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var fields = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}"))
                : string.Empty;
            owner.Lines.Enqueue($"{category} {logLevel} {formatter(state, exception)} {fields} {exception}");
        }
    }
}

public sealed class ObservabilityTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public void Telemetry_and_sentry_are_off_by_default()
    {
        using var host = api.Factory.WithWebHostBuilder(_ => { });

        Assert.Null(host.Services.GetService<TracerProvider>());
        Assert.False(SentrySdk.IsEnabled);
        Assert.False(Observability.OpenTelemetryEnabled(host.Services.GetRequiredService<IConfiguration>()));
        Assert.False(Observability.SentryEnabled(host.Services.GetRequiredService<IConfiguration>()));
    }

    [Fact]
    public void An_endpoint_switches_the_trace_provider_on_without_any_network_call()
    {
        using var host = api.Factory.WithWebHostBuilder(builder => builder.UseSetting("OpenTelemetry:Endpoint", "http://127.0.0.1:1"));

        // Resolving the provider is enough; nothing is sent until a span is exported, and nobody listens on port 1.
        Assert.NotNull(host.Services.GetService<TracerProvider>());
    }

    [Theory]
    [InlineData("/health", false)]
    [InlineData("/health/ready", false)]
    [InlineData("/api/v1/me", true)]
    public void Health_is_kept_out_of_traces(string path, bool traced)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;

        Assert.Equal(traced, Observability.ShouldTrace(context));
    }

    [Fact]
    public async Task A_failed_login_leaves_a_log_line_without_password_token_or_address()
    {
        var logs = new CapturingLoggerProvider();
        using var host = api.Factory.WithWebHostBuilder(builder => builder.ConfigureLogging(l => l.AddProvider(logs)));
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("Origin", "https://app.test");
        const string password = "Sup3r-secret-password-123";
        const string email = "victim@example.test";

        var response = await client.PostAsJsonAsync("/api/v1/auth/login?token=abc123tokenvalue", new { email, password });

        Assert.False(response.IsSuccessStatusCode);
        var all = string.Join("\n", logs.Lines);
        Assert.Contains("/api/v1/auth/login", all, StringComparison.Ordinal);
        Assert.Contains("responded 401", all, StringComparison.Ordinal);
        Assert.DoesNotContain(password, all, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123tokenvalue", all, StringComparison.Ordinal);
        Assert.DoesNotContain(email, all, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_health_probe_is_not_logged()
    {
        var logs = new CapturingLoggerProvider();
        using var host = api.Factory.WithWebHostBuilder(builder => builder.ConfigureLogging(l => l.AddProvider(logs)));

        await host.CreateClient().GetAsync("/health");

        Assert.DoesNotContain(logs.Lines, line => line.Contains("/health", StringComparison.Ordinal));
    }
}

public sealed class ObservabilityScrubbingTests
{
    [Fact]
    public void Sentry_events_lose_bodies_cookies_secret_headers_queries_and_addresses()
    {
        var ev = new SentryEvent { Message = "Login failed for ada@example.test at /confirm?token=SECRET" };
        ev.Request.Data = "{\"password\":\"hunter2\"}";
        ev.Request.Cookies = "__Host-scentia=session";
        ev.Request.QueryString = "token=SECRET";
        ev.Request.Url = "https://api.test/api/v1/auth/confirm-email?token=SECRET&email=ada@example.test";
        ev.Request.Headers["Authorization"] = "Bearer abc";
        ev.Request.Headers["cookie"] = "a=b";
        ev.Request.Headers["User-Agent"] = "test";
        ev.User.Email = "ada@example.test";
        ev.User.IpAddress = "203.0.113.5";
        var crumb = Observability.Scrub(new Breadcrumb("GET https://x.test/a?token=SECRET for ada@example.test", "http"));

        var scrubbed = Observability.Scrub(ev);
        var text = string.Join("|",
            scrubbed.Message?.Message, scrubbed.Request.Url, scrubbed.Request.Data, scrubbed.Request.Cookies, scrubbed.Request.QueryString,
            scrubbed.User.Email, scrubbed.User.IpAddress, string.Join(",", scrubbed.Request.Headers.Select(h => $"{h.Key}={h.Value}")),
            crumb.Message);

        Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ada@example.test", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", text, StringComparison.Ordinal);
        Assert.DoesNotContain("__Host-scentia", text, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.5", text, StringComparison.Ordinal);
        Assert.Contains("User-Agent=test", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Sentry_options_send_no_personal_data_or_request_bodies()
    {
        var options = new Sentry.AspNetCore.SentryAspNetCoreOptions();

        Observability.ConfigureSentry(options);

        Assert.False(options.SendDefaultPii);
        Assert.Equal(Sentry.Extensibility.RequestSize.None, options.MaxRequestBodySize);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", "", true)]
    [InlineData("http://otel:4318", "https://key@o1.ingest.sentry.io/1", true)]
    [InlineData("not a url", null, false)]
    [InlineData(null, "not a dsn", false)]
    public void Telemetry_settings_are_optional_in_production_but_must_be_well_formed(string? endpoint, string? dsn, bool ok)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Web:BaseUrl"] = "https://scentia.example",
            ["AllowedHosts"] = "scentia.example",
            ["ConnectionStrings:Default"] = "Host=db;Database=s;Username=u;Password=p;SSL Mode=Require",
            ["DataProtection:CertificatePath"] = "/keys/k.pfx",
            ["Mail:Host"] = "smtp.example",
            ["Mail:UseTls"] = "true",
            ["Security:HumanCheck:SecretKey"] = "x",
            ["OpenTelemetry:Endpoint"] = endpoint,
            ["Sentry:Dsn"] = dsn,
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        Assert.Equal(ok, ProductionSettingsCheck.Problems(configuration).Count == 0);
    }
}
