using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scentia.Community.Application;
using Scentia.Contracts;

namespace Scentia.Community.Infrastructure;

public static class CommunityModule
{
    public static IServiceCollection AddCommunityModule(this IServiceCollection services)
    {
        services.AddDbContext<CommunityDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", CommunityDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<CommunityOptions>().BindConfiguration("Community");
        services.AddScoped<ICommunityStore, EfCommunityStore>();
        services.AddScoped<IModuleHealth, CommunityHealth>();
        services.AddScoped<CommunityService>();
        services.AddScoped<ReviewService>();
        services.AddScoped<RankingService>();
        services.AddScoped<CollectionService>();
        services.AddScoped<Scentia.Contracts.ICommunityModeration, CommunityModeration>();
        services.AddScoped<IRetentionTask, ScoreRefreshTask>();
        services.AddScoped<CommunityUserData>();
        services.AddScoped<IUserDataExporter>(sp => sp.GetRequiredService<CommunityUserData>());
        services.AddScoped<IUserDataEraser>(sp => sp.GetRequiredService<CommunityUserData>());
        return services;
    }

    public static async Task MigrateCommunityIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CommunityDb>().Database.MigrateAsync();
    }
}
