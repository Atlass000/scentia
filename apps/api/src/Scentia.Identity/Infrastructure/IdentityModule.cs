using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

public static class IdentityModule
{
    /// <summary>Registers everything the Identity module needs. Configuration is read lazily.</summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IdentityDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", IdentityDb.Schema));
        });

        var dataProtection = services.AddDataProtection()
            .SetApplicationName("scentia")
            .PersistKeysToDbContext<IdentityDb>();
        ProtectKeysIfConfigured(dataProtection, configuration);

        services.AddIdentityCore<AppUser>(options =>
            {
                // ASVS V6.2: length over composition rules; breached/common password checks come with step 4.
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Tokens.PasswordResetTokenProvider = ShortLivedTokenOptions.ProviderName;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityDb>()
            .AddSignInManager()
            .AddPasswordValidator<CommonPasswordValidator>()
            .AddPasswordValidator<BreachedPasswordValidator>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<ShortLivedTokenProvider>(ShortLivedTokenOptions.ProviderName);

        // Breached-password lookup: only a hash prefix leaves the server. The switch is read when first used, so host
        // configuration added later (tests, offline development) still applies.
        services.AddHttpClient<HibpBreachedPasswordChecker>(c =>
            {
                c.BaseAddress = new Uri(HibpBreachedPasswordChecker.Host);
                c.Timeout = TimeSpan.FromSeconds(2);
                c.MaxResponseContentBufferSize = 256 * 1024;
                c.DefaultRequestHeaders.UserAgent.ParseAdd("scentia-password-check");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<IBreachedPasswordChecker>(provider =>
            provider.GetRequiredService<IConfiguration>().GetValue("Security:BreachCheck:Enabled", true)
                ? provider.GetRequiredService<HibpBreachedPasswordChecker>()
                : new NoBreachedPasswordChecker());

        // Human check (Cloudflare Turnstile) for sign-up. Read when first used, like the switch above.
        services.AddHttpClient<TurnstileHumanCheck>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(3);
                c.MaxResponseContentBufferSize = 64 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<IHumanCheck>(provider =>
            provider.GetRequiredService<IConfiguration>().GetValue("Security:HumanCheck:Enabled", true)
                ? provider.GetRequiredService<TurnstileHumanCheck>()
                : new NoHumanCheck());

        services.TryAddScoped<ISecurityStampValidator, SecurityStampValidator<AppUser>>();
        // A password change or "sign out everywhere" must take effect on the very next request.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, ConfigureSessionCookie)
            // Identity signs these out when a stale session is rejected; they must exist even though we do not use
            // external sign-in (without them a rejected session ends in a 500).
            .AddCookie(IdentityConstants.ExternalScheme, o => o.Cookie.Name = "__Host-scentia-external")
            // Pending step between "password accepted" and "second factor done": short-lived, same hardening as the session.
            .AddCookie(IdentityConstants.TwoFactorUserIdScheme, ConfigurePendingCookie)
            .AddCookie(IdentityConstants.TwoFactorRememberMeScheme, o => o.Cookie.Name = "__Host-scentia-2fa-remember");

        // Deny by default: every endpoint needs a signed-in user unless it says AllowAnonymous (ASVS V8).
        services.AddAuthorization(o =>
        {
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            o.AddPolicy(Api.TwoFactorEndpoints.PendingPolicy, p => p
                .AddAuthenticationSchemes(IdentityConstants.TwoFactorUserIdScheme)
                .RequireAuthenticatedUser());
        });
        services.AddOptions<TwoFactorOptions>().BindConfiguration("Security:TwoFactor");
        services.AddScoped<IRecoveryCodeStore, EfRecoveryCodeStore>();
        services.AddScoped<TwoFactorService>();

        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));
        services.AddOptions<WebOptions>().BindConfiguration("Web");
        services.AddOptions<MailOptions>().BindConfiguration("Mail");
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IMailSender, SmtpMailSender>();
        services.AddScoped<IAuditLog, EfAuditLog>();
        services.AddScoped<Invitations>();
        services.AddScoped<Scentia.Contracts.IInvitationAdmin>(sp => sp.GetRequiredService<Invitations>());
        services.AddScoped<Scentia.Identity.Application.IInvitationGate>(sp => sp.GetRequiredService<Invitations>());
        services.AddScoped<RegistrationService>();
        services.AddScoped<LoginService>();
        services.AddScoped<AccountService>();
        services.AddScoped<ExportService>();
        services.AddScoped<MarketingService>();
        services.AddScoped<Scentia.Contracts.IUserDataExporter, IdentityDataExporter>();
        services.AddScoped<Scentia.Contracts.IAccountAge, IdentityAccountAge>();
        services.AddScoped<Scentia.Contracts.IAccountAges, IdentityAccountAges>();
        services.AddScoped<Scentia.Contracts.IRetentionTask, IdentityRetention>();
        services.AddScoped<IdentityUserAdmin>();
        services.AddScoped<Scentia.Contracts.IUserAdmin>(sp => sp.GetRequiredService<IdentityUserAdmin>());
        services.AddScoped<Scentia.Contracts.IModuleHealth>(sp => sp.GetRequiredService<IdentityUserAdmin>());
        return services;
    }

    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AbsoluteTimeout = TimeSpan.FromHours(12);

    // ASVS V7: HttpOnly, Secure, SameSite=Strict, host-bound cookie; idle and absolute timeouts; API answers 401/403, not redirects.
    private static void ConfigureSessionCookie(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = "__Host-scentia";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = IdleTimeout;
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = async context =>
        {
            var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
            if (context.Properties.Items.TryGetValue(Application.LoginService.LoginAtKey, out var at)
                && DateTimeOffset.TryParse(at, out var loggedInAt)
                && clock.GetUtcNow() - loggedInAt > AbsoluteTimeout)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            await SecurityStampValidator.ValidatePrincipalAsync(context);
        };
    }

    private static void ConfigurePendingCookie(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = "__Host-scentia-2fa";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(15);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    }

    /// <summary>Production must never run with two-step sign-in switched off.</summary>
    public static void EnsureTwoFactorRequiredInProduction(this WebApplication app)
    {
        if (app.Environment.IsProduction()
            && !app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<TwoFactorOptions>>().Value.Required)
        {
            throw new InvalidOperationException("Security:TwoFactor:Required cannot be false in Production.");
        }
    }

    /// <summary>Applies pending migrations when <c>Database:MigrateOnStartup</c> is true (development and tests only).</summary>
    public static async Task MigrateIdentityIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDb>().Database.MigrateAsync();
    }

    /// <summary>
    /// Encrypts the data-protection keys stored in PostgreSQL with a certificate (ASVS V6.4), so a copy of the database
    /// alone cannot open sealed values (authenticator secrets, signed links). Switched on by
    /// <c>DataProtection:CertificatePath</c> (+ <c>DataProtection:CertificatePassword</c>); Production refuses to start without it.
    /// </summary>
    private static void ProtectKeysIfConfigured(IDataProtectionBuilder builder, IConfiguration configuration)
    {
        var path = configuration["DataProtection:CertificatePath"];
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!File.Exists(path))
        {
            throw new InvalidOperationException("DataProtection:CertificatePath does not point to a file.");
        }

        builder.ProtectKeysWithCertificate(
            System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                path, configuration["DataProtection:CertificatePassword"]));
    }
}
