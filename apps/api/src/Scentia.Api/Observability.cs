using OpenTelemetry;
using System.Text.RegularExpressions;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Sentry;

namespace Scentia.Api;

/// <summary>
/// Logs, traces, metrics and optional error tracking. Everything outside the console is off until configured:
/// <c>OpenTelemetry:Endpoint</c> switches the OTLP export on, <c>Sentry:Dsn</c> switches Sentry on.
/// Nothing here records request bodies, cookies, authorization headers, query strings or e-mail addresses.
/// </summary>
public static partial class Observability
{
    public const string ServiceName = "scentia-api";
    public const string HealthPath = "/health";

    public static bool OpenTelemetryEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["OpenTelemetry:Endpoint"]);

    public static bool SentryEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Sentry:Dsn"]);

    public static void AddScentiaObservability(this WebApplicationBuilder builder)
    {
        // One JSON object per line for the log collector; plain, readable lines on a developer machine.
        if (!builder.Environment.IsDevelopment())
        {
            builder.Logging.AddJsonConsole(options =>
            {
                options.IncludeScopes = false;
                options.UseUtcTimestamp = true;
                options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
            });
        }

        if (OpenTelemetryEnabled(builder.Configuration))
        {
            var endpoint = new Uri(builder.Configuration["OpenTelemetry:Endpoint"]!.Trim(), UriKind.Absolute);
            builder.Services.AddOpenTelemetry()
                .ConfigureResource(resource => resource.AddService(ServiceName))
                .WithTracing(tracing => tracing
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.Filter = ShouldTrace;
                        options.RecordException = false;
                    })
                    .AddHttpClientInstrumentation()
                    .AddSource("Npgsql"))
                .WithMetrics(metrics => metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddMeter("Npgsql"))
                // Credentials for a hosted collector go in OTEL_EXPORTER_OTLP_HEADERS (a secret, never in git).
                .UseOtlpExporter(OtlpExportProtocol.HttpProtobuf, endpoint);
        }

        if (SentryEnabled(builder.Configuration))
        {
            builder.WebHost.UseSentry(options =>
            {
                options.Dsn = builder.Configuration["Sentry:Dsn"]!.Trim();
                options.Environment = builder.Environment.EnvironmentName;
                ConfigureSentry(options);
            });
        }
    }

    /// <summary>Sentry settings that keep personal data and secrets out of every event.</summary>
    public static void ConfigureSentry(Sentry.AspNetCore.SentryAspNetCoreOptions options)
    {
        options.SendDefaultPii = false;
        options.MaxRequestBodySize = Sentry.Extensibility.RequestSize.None;
        options.TracesSampleRate = 0;
        options.AttachStacktrace = false;
        options.SetBeforeSend((sentryEvent, _) => Scrub(sentryEvent));
        options.SetBeforeBreadcrumb(breadcrumb => Scrub(breadcrumb));
    }

    /// <summary>The health probe runs every few seconds and says nothing useful, so it stays out of traces.</summary>
    public static bool ShouldTrace(HttpContext context) =>
        !context.Request.Path.StartsWithSegments(HealthPath, StringComparison.OrdinalIgnoreCase);

    private static readonly string[] SensitiveHeaders =
        ["Cookie", "Set-Cookie", "Authorization", "Proxy-Authorization", "X-Api-Key", "X-Csrf-Token", "Stripe-Signature"];

    /// <summary>Removes bodies, cookies, secret headers, query strings and e-mail addresses from an event.</summary>
    public static SentryEvent Scrub(SentryEvent sentryEvent)
    {
        var request = sentryEvent.Request;
        request.Data = null;
        request.Cookies = null;
        request.QueryString = null;
        request.Url = request.Url is null ? null : Redact(request.Url);
        foreach (var name in request.Headers.Keys.ToList())
        {
            if (SensitiveHeaders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                request.Headers.Remove(name);
            }
        }

        request.Env.Clear();

        sentryEvent.User.Email = null;
        sentryEvent.User.Username = null;
        sentryEvent.User.IpAddress = null;

        if (sentryEvent.Message is { } message)
        {
            message.Message = message.Message is null ? null : Redact(message.Message);
            message.Formatted = message.Formatted is null ? null : Redact(message.Formatted);
        }

        if (sentryEvent.SentryExceptions is { } exceptions)
        {
            foreach (var exception in exceptions)
            {
                exception.Value = exception.Value is null ? null : Redact(exception.Value);
            }
        }

        // Breadcrumbs are scrubbed one by one as they are recorded (SetBeforeBreadcrumb), before they reach an event.
        return sentryEvent;
    }

    public static Breadcrumb Scrub(Breadcrumb breadcrumb)
    {
        var data = breadcrumb.Data is null ? null : breadcrumb.Data.ToDictionary(pair => pair.Key, pair => Redact(pair.Value));
        return new Breadcrumb(
            Redact(breadcrumb.Message ?? string.Empty),
            breadcrumb.Type ?? "default",
            data,
            breadcrumb.Category,
            breadcrumb.Level);
    }

    /// <summary>Replaces e-mail addresses and anything after a '?' (query strings carry tokens) with a marker.</summary>
    public static string Redact(string text)
    {
        var withoutQuery = QueryString().Replace(text, "?[redacted]");
        return Email().Replace(withoutQuery, "[email]");
    }

    [GeneratedRegex(@"\?[^\s""']*")]
    private static partial Regex QueryString();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();
}

/// <summary>
/// One log line per request: method, path, status and time. No query string, headers or body, so a failed sign-in
/// leaves a line that can be searched but cannot leak a password or token. The health probe is not logged.
/// </summary>
public sealed class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> log)
{
    /// <summary>Removes line breaks and caps the length so a crafted path cannot forge extra log lines.</summary>
    private static string OneLine(string value)
    {
        var clean = value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
        return clean.Length > 256 ? clean[..256] : clean;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            if (!context.Request.Path.StartsWithSegments(Observability.HealthPath, StringComparison.OrdinalIgnoreCase))
            {
                var status = context.Response.StatusCode;
                log.Log(
                    status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information,
                    "HTTP {Method} {Path} responded {Status} in {ElapsedMs} ms",
                    OneLine(context.Request.Method),
                    OneLine(Observability.Redact(context.Request.Path.Value ?? string.Empty)),
                    status,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
