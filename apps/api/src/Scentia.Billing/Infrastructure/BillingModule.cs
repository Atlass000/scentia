using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Scentia.Billing.Application;
using Scentia.Contracts;

namespace Scentia.Billing.Infrastructure;

public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddDbContext<BillingDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", BillingDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<BillingOptions>().BindConfiguration("Billing");
        services.AddSingleton<PlanCatalog>();
        services.AddScoped<IBillingStore, EfBillingStore>();
        services.AddHttpClient<IPaymentGateway, StripeHttpGateway>(c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<BillingAdminView>();
        services.AddScoped<IBillingAdmin>(sp => sp.GetRequiredService<BillingAdminView>());
        services.AddScoped<IModuleHealth>(sp => sp.GetRequiredService<BillingAdminView>());
        services.AddScoped<BillingService>();
        services.AddScoped<WebhookProcessor>();
        // The active payment provider. Only Stripe exists today; a second one adds a case here and nothing else changes.
        services.AddScoped<IPaymentProvider>(sp =>
        {
            var name = sp.GetRequiredService<IConfiguration>()["Billing:Provider"] ?? "stripe";
            return name.Equals("stripe", StringComparison.OrdinalIgnoreCase)
                ? ActivatorUtilities.CreateInstance<StripePaymentProvider>(sp)
                : throw new InvalidOperationException($"Billing:Provider '{name}' is not supported.");
        });
        services.AddScoped<IPaidPlanSource, PaidPlanSource>();
        services.AddScoped<BillingUserData>();
        services.AddScoped<IUserDataExporter>(sp => sp.GetRequiredService<BillingUserData>());
        services.AddScoped<IUserDataEraser>(sp => sp.GetRequiredService<BillingUserData>());
        return services;
    }

    /// <summary>
    /// Live payments stay off until the owner approves them: the API refuses to start with a live Stripe key
    /// unless <c>Billing:AllowLive</c> is true.
    /// </summary>
    public static void EnsureNoLiveStripeKeyUnlessAllowed(this WebApplication app)
    {
        var provider = app.Configuration["Billing:Provider"] ?? "stripe";
        if (!provider.Equals("stripe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Billing:Provider '{provider}' is not supported (only 'stripe').");
        }

        var o = app.Services.GetRequiredService<IOptions<BillingOptions>>().Value;
        var key = o.SecretKey ?? string.Empty;
        if (!o.AllowLive && (key.StartsWith("sk_live_", StringComparison.Ordinal) || key.StartsWith("rk_live_", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("A live Stripe key is configured but Billing:AllowLive is false. Live payments need the owner's approval.");
        }
    }

    public static async Task MigrateBillingIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BillingDb>().Database.MigrateAsync();
    }
}
