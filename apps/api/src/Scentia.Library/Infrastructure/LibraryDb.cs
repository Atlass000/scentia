using Microsoft.EntityFrameworkCore;
using Scentia.Library.Domain;

namespace Scentia.Library.Infrastructure;

/// <summary>Database context of the Library module. Owns the <c>library</c> schema only.</summary>
public sealed class LibraryDb(DbContextOptions<LibraryDb> options) : DbContext(options)
{
    public const string Schema = "library";

    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<TasteProfile> TasteProfiles => Set<TasteProfile>();
    public DbSet<SearchHistoryEntry> SearchHistory => Set<SearchHistoryEntry>();
    public DbSet<UsageCounter> UsageCounters => Set<UsageCounter>();
    public DbSet<AnonymousUsage> AnonymousUsage => Set<AnonymousUsage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<TasteProfile>(t =>
        {
            t.ToTable("taste_profiles");
            t.HasKey(x => x.UserId);
            t.Property(x => x.Strength).HasMaxLength(16);
        });

        builder.Entity<Favorite>(f =>
        {
            f.ToTable("favorites");
            f.HasKey(x => new { x.UserId, x.FragranceId });
            f.Property(x => x.FragranceId).HasMaxLength(200);
        });

        builder.Entity<SearchHistoryEntry>(h =>
        {
            h.ToTable("search_history");
            h.HasKey(x => x.Id);
            h.Property(x => x.Preference).HasMaxLength(16).IsRequired();
            h.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        builder.Entity<UsageCounter>(c =>
        {
            c.ToTable("usage_counters");
            c.HasKey(x => new { x.UserId, x.Day });
        });

        builder.Entity<AnonymousUsage>(a =>
        {
            a.ToTable("anonymous_usage");
            a.HasKey(x => new { x.Key, x.Day });
            a.Property(x => x.Key).HasMaxLength(64);
            a.HasIndex(x => x.Day);
        });
    }
}
