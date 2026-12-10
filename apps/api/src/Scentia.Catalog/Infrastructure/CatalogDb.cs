using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

/// <summary>Database context of the Catalog module. Owns the <c>catalog</c> schema only.</summary>
public sealed class CatalogDb(DbContextOptions<CatalogDb> options) : DbContext(options)
{
    public const string Schema = "catalog";

    public DbSet<Fragrance> Fragrances => Set<Fragrance>();
    public DbSet<FragranceNote> FragranceNotes => Set<FragranceNote>();
    public DbSet<Accord> Accords => Set<Accord>();
    public DbSet<SourceRef> FragranceSources => Set<SourceRef>();
    public DbSet<SourceCacheEntry> SourceCache => Set<SourceCacheEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<Fragrance>(f =>
        {
            f.ToTable("fragrances");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasMaxLength(200);
            f.Property(x => x.Name).HasMaxLength(200).IsRequired();
            f.Property(x => x.House).HasMaxLength(100).IsRequired();
            f.Property(x => x.HouseSlug).HasMaxLength(120).IsRequired();
            f.Property(x => x.Concentration).HasMaxLength(60);
            f.Property(x => x.Family).HasMaxLength(60);
            f.Property(x => x.Description).HasMaxLength(2000);
            f.Property(x => x.Gender).HasConversion<string>().HasMaxLength(16);
            f.Property(x => x.Category).HasConversion<string>().HasMaxLength(16);
            f.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            f.Ignore(x => x.NoteIds);
            f.HasIndex(x => x.HouseSlug);
            f.HasIndex(x => x.Status);
            f.HasMany(x => x.Notes).WithOne().HasForeignKey(n => n.FragranceId).OnDelete(DeleteBehavior.Cascade);
            f.HasMany(x => x.Accords).WithOne().HasForeignKey(a => a.FragranceId).OnDelete(DeleteBehavior.Cascade);
            f.HasMany(x => x.Sources).WithOne().HasForeignKey(s => s.FragranceId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FragranceNote>(n =>
        {
            n.ToTable("fragrance_notes");
            n.HasKey(x => new { x.FragranceId, x.Tier, x.NoteId });
            n.Property(x => x.FragranceId).HasMaxLength(200);
            n.Property(x => x.NoteId).HasMaxLength(60);
            n.Property(x => x.Tier).HasConversion<string>().HasMaxLength(16);
            n.HasIndex(x => x.NoteId);
        });

        builder.Entity<Accord>(a =>
        {
            a.ToTable("accords");
            a.HasKey(x => new { x.FragranceId, x.Name });
            a.Property(x => x.FragranceId).HasMaxLength(200);
            a.Property(x => x.Name).HasMaxLength(60);
        });

        builder.Entity<SourceRef>(s =>
        {
            s.ToTable("fragrance_sources");
            s.HasKey(x => new { x.FragranceId, x.Source, x.SourceId });
            s.Property(x => x.FragranceId).HasMaxLength(200);
            s.Property(x => x.Source).HasMaxLength(32);
            s.Property(x => x.SourceId).HasMaxLength(100);
            s.Property(x => x.Url).HasMaxLength(500);
            s.Property(x => x.Attribution).HasMaxLength(200).IsRequired();
            s.Property(x => x.License).HasMaxLength(200).IsRequired();
        });

        builder.Entity<SourceCacheEntry>(c =>
        {
            c.ToTable("source_cache");
            c.HasKey(x => x.Key);
            c.Property(x => x.Key).HasMaxLength(400);
            c.HasIndex(x => x.ExpiresAt);
        });
    }
}
