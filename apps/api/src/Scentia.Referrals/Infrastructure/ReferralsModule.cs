using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scentia.Contracts;
using Scentia.Referrals.Application;

namespace Scentia.Referrals.Infrastructure;

public static class ReferralsModule
{
    public static IServiceCollection AddReferralsModule(this IServiceCollection services)
    {
        services.AddDbContext<ReferralsDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", ReferralsDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<ReferralOptions>().BindConfiguration("Referrals");
        services.AddScoped<IReferralStore, EfReferralStore>();
        services.AddScoped<ReferralAdminView>();
        services.AddScoped<IReferralAdmin>(sp => sp.GetRequiredService<ReferralAdminView>());
        services.AddScoped<IModuleHealth>(sp => sp.GetRequiredService<ReferralAdminView>());
        services.AddScoped<ReferralService>();
        services.AddScoped<IPlanGrantSource, GrantSource>();
        services.AddScoped<ISearchCompletedListener, RewardListener>();
        services.AddScoped<ReferralUserData>();
        services.AddScoped<IUserDataExporter>(sp => sp.GetRequiredService<ReferralUserData>());
        services.AddScoped<IUserDataEraser>(sp => sp.GetRequiredService<ReferralUserData>());
        return services;
    }

    public static async Task MigrateReferralsIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReferralsDb>().Database.MigrateAsync();
    }
}
