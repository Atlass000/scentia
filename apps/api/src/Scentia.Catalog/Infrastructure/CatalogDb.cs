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
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Series> SeriesLines => Set<Series>();
    public DbSet<FragranceV2> FragrancesV2 => Set<FragranceV2>();
    public DbSet<Variant> Variants => Set<Variant>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<Seller> Sellers => Set<Seller>();
    public DbSet<Feed> Feeds => Set<Feed>();
    public DbSet<FeedRun> FeedRuns => Set<FeedRun>();
    public DbSet<MatchCandidate> MatchCandidates => Set<MatchCandidate>();
    public DbSet<FeedMatch> FeedMatches => Set<FeedMatch>();
    public DbSet<OfferPricePoint> PricePoints => Set<OfferPricePoint>();
    public DbSet<Provenance> Provenances => Set<Provenance>();
    public DbSet<FragranceAlias> Aliases => Set<FragranceAlias>();
    public DbSet<StagedCandidate> StagedCandidates => Set<StagedCandidate>();
    public DbSet<SourceSyncState> SourceSyncStates => Set<SourceSyncState>();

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
            f.Property(x => x.PhotoUrl).HasMaxLength(500);
            f.Property(x => x.PhotoLicence).HasMaxLength(40);
            f.Property(x => x.PhotoAuthor).HasMaxLength(200);
            f.Property(x => x.PhotoSourceUrl).HasMaxLength(500);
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

        builder.Entity<Brand>(b =>
        {
            b.ToTable("brands");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasMaxLength(120);
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.Property(x => x.Country).HasMaxLength(60);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<Series>(sr =>
        {
            sr.ToTable("series");
            sr.HasKey(x => x.Id);
            sr.Property(x => x.Id).HasMaxLength(200);
            sr.Property(x => x.BrandId).HasMaxLength(120).IsRequired();
            sr.Property(x => x.Name).HasMaxLength(100).IsRequired();
            sr.HasOne<Brand>().WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<FragranceV2>(f =>
        {
            f.ToTable("fragrances_v2");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasMaxLength(200);
            f.Property(x => x.BrandId).HasMaxLength(120).IsRequired();
            f.Property(x => x.SeriesId).HasMaxLength(200);
            f.Property(x => x.Name).HasMaxLength(200).IsRequired();
            f.Property(x => x.Family).HasMaxLength(60);
            f.Property(x => x.Description).HasMaxLength(2000);
            f.Property(x => x.Gender).HasConversion<string>().HasMaxLength(16);
            f.Property(x => x.Category).HasConversion<string>().HasMaxLength(16);
            f.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            f.Property(x => x.SearchKey).HasMaxLength(320).HasDefaultValue("");
            f.HasIndex(x => x.SearchKey);
            f.HasIndex(x => x.BrandId);
            f.HasIndex(x => x.Status);
            f.HasOne<Brand>().WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Restrict);
            f.HasOne<Series>().WithMany().HasForeignKey(x => x.SeriesId).OnDelete(DeleteBehavior.SetNull);
            f.HasMany(x => x.Variants).WithOne().HasForeignKey(v => v.FragranceId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Variant>(v =>
        {
            v.ToTable("variants");
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).HasMaxLength(260);
            v.Property(x => x.FragranceId).HasMaxLength(200).IsRequired();
            v.Property(x => x.Concentration).HasMaxLength(60);
            v.Property(x => x.Edition).HasMaxLength(100);
            v.Property(x => x.Gtin).HasMaxLength(14);
            v.HasIndex(x => x.Gtin);
        });

        builder.Entity<Offer>(o =>
        {
            o.ToTable("offers");
            o.HasKey(x => x.Id);
            o.Property(x => x.Id).HasMaxLength(100);
            o.Property(x => x.VariantId).HasMaxLength(260).IsRequired();
            o.Property(x => x.Seller).HasMaxLength(100).IsRequired();
            o.Property(x => x.Url).HasMaxLength(500).IsRequired();
            o.Property(x => x.Price).HasPrecision(12, 2);
            o.Property(x => x.Currency).HasMaxLength(3);
            o.Property(x => x.SellerId).HasMaxLength(100);
            o.Property(x => x.Source).HasMaxLength(16).IsRequired();
            o.HasIndex(x => new { x.VariantId, x.SellerId, x.SizeMl });
            o.HasOne<Variant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Feed>(f =>
        {
            f.ToTable("feeds");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasMaxLength(100);
            f.Property(x => x.SellerId).HasMaxLength(100).IsRequired();
            f.Property(x => x.Url).HasMaxLength(500).IsRequired();
            f.Property(x => x.LastStatus).HasMaxLength(16);
            f.HasIndex(x => x.SellerId);
        });

        builder.Entity<FeedRun>(r =>
        {
            r.ToTable("feed_runs");
            r.HasKey(x => x.Id);
            r.Property(x => x.FeedId).HasMaxLength(100).IsRequired();
            r.Property(x => x.Status).HasMaxLength(16).IsRequired();
            r.HasIndex(x => new { x.FeedId, x.At });
        });

        builder.Entity<Seller>(s =>
        {
            s.ToTable("sellers");
            s.HasKey(x => x.Id);
            s.Property(x => x.Id).HasMaxLength(100);
            s.Property(x => x.Name).HasMaxLength(100).IsRequired();
            s.Property(x => x.SiteUrl).HasMaxLength(200).IsRequired();
            s.Property(x => x.Country).HasMaxLength(2).IsRequired();
            s.Property(x => x.SourceType).HasMaxLength(16).IsRequired();
            s.Property(x => x.Status).HasMaxLength(16).IsRequired();
            s.Property(x => x.Note).HasMaxLength(300);
            s.Property(x => x.KeepHistory).HasDefaultValue(false);
        });

        builder.Entity<MatchCandidate>(m =>
        {
            m.ToTable("match_candidates");
            m.HasKey(x => x.Id);
            m.Property(x => x.SellerId).HasMaxLength(100).IsRequired();
            m.Property(x => x.RowKey).HasMaxLength(64).IsRequired();
            m.Property(x => x.FeedBrand).HasMaxLength(100).IsRequired();
            m.Property(x => x.FeedName).HasMaxLength(100).IsRequired();
            m.Property(x => x.Url).HasMaxLength(500).IsRequired();
            m.Property(x => x.Price).HasPrecision(12, 2);
            m.Property(x => x.Candidates).HasMaxLength(4000).IsRequired();
            m.Property(x => x.Status).HasMaxLength(16).IsRequired();
            m.HasIndex(x => new { x.SellerId, x.RowKey }).IsUnique();
            m.HasIndex(x => new { x.Status, x.LastSeenAt });
            m.HasOne<Seller>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FeedMatch>(m =>
        {
            m.ToTable("feed_matches");
            m.HasKey(x => x.Id);
            m.Property(x => x.SellerId).HasMaxLength(100).IsRequired();
            m.Property(x => x.RowKey).HasMaxLength(64).IsRequired();
            m.Property(x => x.VariantId).HasMaxLength(260).IsRequired();
            m.Property(x => x.FeedBrand).HasMaxLength(100).IsRequired();
            m.Property(x => x.FeedName).HasMaxLength(100).IsRequired();
            m.HasIndex(x => new { x.SellerId, x.RowKey }).IsUnique();
            m.HasOne<Seller>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Cascade);
            m.HasOne<Variant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OfferPricePoint>(p =>
        {
            p.ToTable("offer_price_points");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedOnAdd();
            p.Property(x => x.VariantId).HasMaxLength(260).IsRequired();
            p.Property(x => x.SellerId).HasMaxLength(100).IsRequired();
            p.Property(x => x.Price).HasPrecision(10, 2);
            p.Property(x => x.Source).HasMaxLength(16).IsRequired();
            p.HasIndex(x => new { x.SellerId, x.VariantId, x.SizeMl, x.SeenAt });
            p.HasIndex(x => x.SeenAt);
            p.ToTable(t => t.HasCheckConstraint("ck_offer_price_points_price", "\"Price\" >= 50 AND \"Price\" <= 100000"));
            p.HasOne<Seller>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Cascade);
            p.HasOne<Variant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Provenance>(p =>
        {
            p.ToTable("provenance");
            p.HasKey(x => x.Id);
            p.Property(x => x.Entity).HasMaxLength(32).IsRequired();
            p.Property(x => x.EntityId).HasMaxLength(260).IsRequired();
            p.Property(x => x.Field).HasMaxLength(60).IsRequired();
            p.Property(x => x.Source).HasMaxLength(32).IsRequired();
            p.Property(x => x.SourceId).HasMaxLength(100);
            p.Property(x => x.Url).HasMaxLength(500);
            p.Property(x => x.License).HasMaxLength(200).IsRequired();
            p.HasIndex(x => new { x.Entity, x.EntityId, x.Field });
        });

        builder.Entity<StagedCandidate>(c =>
        {
            c.ToTable("staging_candidates");
            c.HasKey(x => x.Id);
            c.Property(x => x.Source).HasMaxLength(32).IsRequired();
            c.Property(x => x.SourceId).HasMaxLength(100).IsRequired();
            c.Property(x => x.Name).HasMaxLength(200).IsRequired();
            c.Property(x => x.Brand).HasMaxLength(100).IsRequired();
            c.Property(x => x.NameKey).HasMaxLength(320).IsRequired();
            c.Property(x => x.Url).HasMaxLength(500);
            c.Property(x => x.Licence).HasMaxLength(40).IsRequired();
            c.Property(x => x.Author).HasMaxLength(200);
            c.Property(x => x.PhotoUrl).HasMaxLength(500);
            c.Property(x => x.PhotoLicence).HasMaxLength(40);
            c.Property(x => x.PhotoAuthor).HasMaxLength(200);
            c.Property(x => x.PhotoSourceUrl).HasMaxLength(500);
            c.Property(x => x.Status).HasMaxLength(16).IsRequired();
            c.Property(x => x.FragranceId).HasMaxLength(200);
            c.HasIndex(x => new { x.Source, x.SourceId }).IsUnique();
            c.HasIndex(x => x.NameKey);
            c.HasIndex(x => new { x.Status, x.CreatedAt });
        });

        builder.Entity<SourceSyncState>(s =>
        {
            s.ToTable("source_sync_state");
            s.HasKey(x => x.Source);
            s.Property(x => x.Source).HasMaxLength(32);
        });

        builder.Entity<FragranceAlias>(a =>
        {
            a.ToTable("fragrance_aliases");
            a.HasKey(x => x.FromId);
            a.Property(x => x.FromId).HasMaxLength(200);
            a.Property(x => x.IntoId).HasMaxLength(200).IsRequired();
            a.HasIndex(x => x.IntoId);
        });
    }
}
