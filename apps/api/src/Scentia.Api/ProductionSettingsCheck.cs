namespace Scentia.Api;

/// <summary>
/// Refuses to start in Production with settings that are fine on a laptop but unsafe on the internet
/// (ASVS V13/V14): plain-http links, any host name accepted, a database without TLS, mail without TLS.
/// </summary>
public static class ProductionSettingsCheck
{
    public static IReadOnlyList<string> Problems(IConfiguration configuration)
    {
        var problems = new List<string>();

        if (!Uri.TryCreate(configuration["Web:BaseUrl"], UriKind.Absolute, out var web) || web.Scheme != Uri.UriSchemeHttps)
        {
            problems.Add("Web:BaseUrl must be the public https address of the website.");
        }

        var hosts = configuration["AllowedHosts"];
        if (string.IsNullOrWhiteSpace(hosts) || hosts.Split(';', StringSplitOptions.TrimEntries).Contains("*"))
        {
            problems.Add("AllowedHosts must list the real host names, not '*'.");
        }

        var connection = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connection))
        {
            problems.Add("ConnectionStrings:Default is not set.");
        }
        else if (!System.Text.RegularExpressions.Regex.IsMatch(connection, @"ssl\s*mode\s*=\s*(require|verify-ca|verify-full)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                 && !configuration.GetValue<bool>("Security:AllowInsecureDatabase"))
        {
            problems.Add("The database connection must use TLS (SSL Mode=Require or stronger).");
        }

        if (string.IsNullOrWhiteSpace(configuration["DataProtection:CertificatePath"]))
        {
            problems.Add("DataProtection:CertificatePath must point to the certificate that encrypts the data-protection keys.");
        }

        var mailHost = configuration["Mail:Host"];
        if (string.IsNullOrWhiteSpace(mailHost) || mailHost.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("Mail:Host must be a real mail server.");
        }

        if (!configuration.GetValue<bool>("Mail:UseTls"))
        {
            problems.Add("Mail:UseTls must be true.");
        }

        if (configuration.GetValue<bool>("Database:MigrateOnStartup") && !configuration.GetValue<bool>("Security:AllowMigrateOnStartup")
            && !configuration.GetValue<bool>("Database:MigrateOnly"))
        {
            problems.Add("Database:MigrateOnStartup is for development; apply migrations as a deployment step.");
        }

        if (!configuration.GetValue("Security:HumanCheck:Enabled", true))
        {
            problems.Add("Security:HumanCheck:Enabled must not be false.");
        }
        else if (string.IsNullOrWhiteSpace(configuration["Security:HumanCheck:SecretKey"]))
        {
            problems.Add("Security:HumanCheck:SecretKey (Cloudflare Turnstile secret) must be set.");
        }

        // Telemetry is optional and never required; a value that is set must at least be well formed.
        var otlp = configuration["OpenTelemetry:Endpoint"];
        if (!string.IsNullOrWhiteSpace(otlp) && !Uri.TryCreate(otlp.Trim(), UriKind.Absolute, out _))
        {
            problems.Add("OpenTelemetry:Endpoint must be an absolute URL (or left empty to switch telemetry off).");
        }

        var dsn = configuration["Sentry:Dsn"];
        if (!string.IsNullOrWhiteSpace(dsn) && !Uri.TryCreate(dsn.Trim(), UriKind.Absolute, out _))
        {
            problems.Add("Sentry:Dsn must be a Sentry DSN URL (or left empty to switch Sentry off).");
        }

        return problems;
    }

    public static void EnsureSafe(WebApplication app)
    {
        if (!app.Environment.IsProduction())
        {
            return;
        }

        var problems = Problems(app.Configuration);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Unsafe Production settings: " + string.Join(" ", problems));
        }
    }
}
