using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scentia.Catalog.Application;
using Scentia.Catalog.Infrastructure.Sources;

namespace Scentia.Catalog.Infrastructure;

public static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        services.AddDbContext<CatalogDb>((provider, db) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            db.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", CatalogDb.Schema));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<SearchOptions>().BindConfiguration("Catalog:Search");
        services.AddOptions<SourcesOptions>().BindConfiguration("Sources:Scento");
        services.AddSingleton<SourceGate>();
        services.AddHttpClient<ScentoAdapter>(client => client.Timeout = TimeSpan.FromSeconds(10))
            // Redirects could lead a request somewhere we never agreed to talk to.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddTransient<ISourceAdapter>(sp => sp.GetRequiredService<ScentoAdapter>());
        services.AddScoped<EfCatalogStore>();
        services.AddScoped<ICatalogStore>(sp => sp.GetRequiredService<IConfiguration>().GetValue<bool>("Catalog:ModelV2")
            ? new V2OverlayCatalogStore(sp.GetRequiredService<EfCatalogStore>(), sp.GetRequiredService<CatalogDb>())
            : sp.GetRequiredService<EfCatalogStore>());
        services.AddScoped<CatalogOffers>();
        services.AddScoped<Scentia.Contracts.IRetentionTask, CatalogRetention>();
        services.AddScoped<FeedImporter>();
        // F10: open-data growth. Everything lands in staging; the nightly job is off until Catalog:SourceSync:Enabled is true.
        services.AddOptions<SourceSyncOptions>().BindConfiguration("Catalog:SourceSync");
        services.AddSingleton<OpenSourceGate>();
        services.AddHttpClient<CommonsClient>(OpenSourceHttp.Configure)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddHttpClient<WikidataSource>(OpenSourceHttp.Configure)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddTransient<ICatalogSource>(sp => sp.GetRequiredService<WikidataSource>());
        services.AddHttpClient<OpenBeautyFactsSource>(OpenSourceHttp.Configure)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddTransient<ICatalogSource>(sp => sp.GetRequiredService<OpenBeautyFactsSource>());
        // Approved photos are copied once to our own storage (Catalog:Photos:Directory) and served from there.
        services.AddOptions<PhotoOptions>().BindConfiguration("Catalog:Photos");
        services.AddSingleton<PhotoStore>();
        services.AddHttpClient<PhotoDownloader>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(OpenSourceHttp.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<CatalogStaging>();
        services.AddScoped<Scentia.Contracts.ICatalogStaging>(sp => sp.GetRequiredService<CatalogStaging>());
        services.AddScoped<Scentia.Contracts.IRetentionTask, CatalogSourceSync>();
        services.AddHttpClient<FeedFetcher>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ScentiaBot/1.0 (+https://github.com/Atlass000/scentia; price feed reader)");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHostedService<FeedRunner>();
        services.AddScoped<Scentia.Contracts.ISellerAdmin>(sp => sp.GetRequiredService<CatalogOffers>());
        services.AddScoped<CatalogAdminService>();
        services.AddScoped<Scentia.Contracts.ICatalogAdmin>(sp => sp.GetRequiredService<CatalogAdminService>());
        services.AddScoped<Scentia.Contracts.IModuleHealth>(sp => sp.GetRequiredService<CatalogAdminService>());
        services.AddSingleton<Scentia.Contracts.INoteVocabulary, NoteVocabularyContract>();
        services.AddScoped<ICatalogBrowse, CatalogBrowseService>();
        services.AddScoped<CatalogReviewService>();
        services.AddScoped<Scentia.Contracts.ICatalogReview>(sp => sp.GetRequiredService<CatalogReviewService>());
        services.AddScoped<CatalogV2Migrator>();
        services.AddScoped<Scentia.Contracts.ICatalogQuality>(sp => sp.GetRequiredService<CatalogV2Migrator>());
        services.AddScoped<SearchService>();
        services.AddScoped<Recommender>();
        services.AddScoped<Scentia.Contracts.IFragranceLookup, CatalogFragranceLookup>();
        return services;
    }

    /// <summary>Applies pending migrations when <c>Database:MigrateOnStartup</c> is true (development and tests only).</summary>
    public static async Task MigrateCatalogIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CatalogDb>().Database.MigrateAsync();
    }
}
