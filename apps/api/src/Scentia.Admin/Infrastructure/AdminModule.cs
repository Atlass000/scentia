using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Admin.Application;
using Scentia.Contracts;

namespace Scentia.Admin.Infrastructure;

public static class AdminModule
{
    public const string Policy = "admin";

    public static IServiceCollection AddAdminModule(this IServiceCollection services)
    {
        services.AddDbContext<AdminDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", AdminDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<AdminOptions>().BindConfiguration("Admin");
        services.AddAuthorizationBuilder().AddPolicy(Policy, p => p.RequireAuthenticatedUser().AddRequirements(new AdminRequirement()));
        services.AddScoped<IAuthorizationHandler, AdminHandler>();
        services.AddScoped<IAdminAudit, EfAdminAudit>();
        services.AddScoped<IModuleHealth>(sp => sp.GetRequiredService<AdminDb>());
        services.AddScoped<AdminService>();
        return services;
    }

    public static async Task MigrateAdminIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AdminDb>().Database.MigrateAsync();
    }

    /// <summary>Makes the configured addresses (and only them) admins. Runs after the migrations, every start.</summary>
    public static async Task ApplyAdminListAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var emails = scope.ServiceProvider.GetRequiredService<IOptions<AdminOptions>>().Value.Emails;
        var (granted, revoked) = await scope.ServiceProvider.GetRequiredService<IUserAdmin>().ApplyAdminListAsync(emails, CancellationToken.None);
        app.Logger.LogInformation("Admin list applied: {Granted} granted, {Revoked} revoked, {Configured} configured.", granted, revoked, emails.Count);
    }
}
