using Microsoft.EntityFrameworkCore;
using Scentia.Community.Domain;

namespace Scentia.Community.Infrastructure;

/// <summary>Database context of the Community module. Owns the <c>community</c> schema only.</summary>
public sealed class CommunityDb(DbContextOptions<CommunityDb> options) : DbContext(options)
{
    public const string Schema = "community";

    public DbSet<Rating> Ratings => Set<Rating>();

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
    }
}
