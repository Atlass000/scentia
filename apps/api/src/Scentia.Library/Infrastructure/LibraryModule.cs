using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scentia.Contracts;
using Scentia.Library.Application;

namespace Scentia.Library.Infrastructure;

public static class LibraryModule
{
    public static IServiceCollection AddLibraryModule(this IServiceCollection services)
    {
        services.AddDbContext<LibraryDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", LibraryDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<LibraryOptions>().BindConfiguration("Library");
        services.AddScoped<ILibraryStore, EfLibraryStore>();
        // The Subscription module (slice 3) will register its own IUserPlan before this one; this is the fallback.
        services.TryAddScoped<IUserPlan, FreePlanProvider>();
        services.AddScoped<ISearchGate, SearchGate>();
        services.AddScoped<LibraryService>();
        services.AddScoped<LibraryUserData>();
        services.AddScoped<IUserDataExporter>(sp => sp.GetRequiredService<LibraryUserData>());
        services.AddScoped<IUserDataEraser>(sp => sp.GetRequiredService<LibraryUserData>());
        return services;
    }

    public static async Task MigrateLibraryIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LibraryDb>().Database.MigrateAsync();
    }
}
