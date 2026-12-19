using Microsoft.EntityFrameworkCore;
using Scentia.Community.Domain;

namespace Scentia.Community.Infrastructure;

/// <summary>Database context of the Community module. Owns the <c>community</c> schema only.</summary>
public sealed class CommunityDb(DbContextOptions<CommunityDb> options) : DbContext(options)
{
    public const string Schema = "community";

    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Nickname> Nicknames => Set<Nickname>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<CollectionItem> CollectionItems => Set<CollectionItem>();
    public DbSet<FragranceScore> Scores => Set<FragranceScore>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<Rating>(r =>
        {
            r.ToTable("ratings", t => t.HasCheckConstraint("ck_ratings_stars", "\"Stars\" between 1 and 5"));
            r.HasKey(x => new { x.UserId, x.FragranceId });
            r.Property(x => x.FragranceId).HasMaxLength(200).IsRequired();
            r.HasIndex(x => x.FragranceId);
        });

        builder.Entity<Nickname>(n =>
        {
            n.ToTable("nicknames");
            n.HasKey(x => x.UserId);
            n.Property(x => x.Value).HasMaxLength(24).IsRequired();
            n.Property(x => x.Normalized).HasMaxLength(24).IsRequired();
            n.HasIndex(x => x.Normalized).IsUnique();
        });

        builder.Entity<Review>(r =>
        {
            r.ToTable("reviews", t => t.HasCheckConstraint("ck_reviews_status", "\"Status\" in ('pending','published','rejected','hidden')"));
            r.HasKey(x => x.Id);
            r.Property(x => x.FragranceId).HasMaxLength(200).IsRequired();
            r.Property(x => x.Text).HasMaxLength(1500).IsRequired();
            r.Property(x => x.Status).HasMaxLength(16).IsRequired();
            r.Property(x => x.Reason).HasMaxLength(16);
            r.HasIndex(x => new { x.UserId, x.FragranceId }).IsUnique();
            r.HasIndex(x => new { x.FragranceId, x.Status });
            r.HasIndex(x => x.Status);
        });

        builder.Entity<Report>(r =>
        {
            r.ToTable("reports");
            r.HasKey(x => x.Id);
            r.Property(x => x.TargetType).HasMaxLength(16).IsRequired();
            r.Property(x => x.Reason).HasMaxLength(16).IsRequired();
            r.Property(x => x.Note).HasMaxLength(200);
            r.HasIndex(x => new { x.ReporterId, x.TargetType, x.TargetId }).IsUnique();
            r.HasIndex(x => x.TargetId);
        });

        builder.Entity<Collection>(c =>
        {
            c.ToTable("collections");
            c.HasKey(x => x.Id);
            c.Property(x => x.Name).HasMaxLength(60).IsRequired();
            c.Property(x => x.Description).HasMaxLength(300).IsRequired();
            c.Property(x => x.Reason).HasMaxLength(16);
            c.HasIndex(x => x.UserId);
        });

        builder.Entity<CollectionItem>(i =>
        {
            i.ToTable("collection_items");
            i.HasKey(x => new { x.CollectionId, x.FragranceId });
            i.Property(x => x.FragranceId).HasMaxLength(200).IsRequired();
            i.HasIndex(x => x.FragranceId);
        });

        builder.Entity<FragranceScore>(f =>
        {
            f.ToTable("fragrance_scores");
            f.HasKey(x => x.FragranceId);
            f.Property(x => x.FragranceId).HasMaxLength(200);
            f.Property(x => x.Confidence).HasMaxLength(8).IsRequired();
        });
    }
}
