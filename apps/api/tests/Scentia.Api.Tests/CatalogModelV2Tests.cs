using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class CatalogModelV2Tests(CatalogFixture api) : IClassFixture<CatalogFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Brand_fragrance_variants_and_provenance_round_trip()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var brandId = $"test-house-{suffix}";
        var fragranceId = $"{brandId}--night";

        db.Brands.Add(new Brand { Id = brandId, Name = "Test House", CreatedAt = Now, UpdatedAt = Now });
        db.FragrancesV2.Add(new FragranceV2
        {
            Id = fragranceId,
            BrandId = brandId,
            Name = "Night",
            CreatedAt = Now,
            UpdatedAt = Now,
            Variants =
            [
                new Variant { Id = $"{fragranceId}--edp", FragranceId = fragranceId, Concentration = "EDP" },
                new Variant { Id = $"{fragranceId}--intense", FragranceId = fragranceId, Concentration = "EDP", Edition = "Intense" },
            ],
        });
        db.Provenances.Add(new Provenance { Entity = "fragrance", EntityId = fragranceId, Field = "name", Source = "scento", License = "on demand", FetchedAt = Now });
        await db.SaveChangesAsync();

        var loaded = await db.FragrancesV2.Include(f => f.Variants).SingleAsync(f => f.Id == fragranceId);
        Assert.Equal(RecordStatus.Draft, loaded.Status);
        Assert.Equal(2, loaded.Variants.Count);
        Assert.Single(await db.Provenances.Where(p => p.EntityId == fragranceId).ToListAsync());
    }

    [Fact]
    public async Task A_fragrance_needs_an_existing_brand()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        db.FragrancesV2.Add(new FragranceV2 { Id = $"nobody--{Guid.NewGuid():n}", BrandId = "no-such-brand", Name = "X", CreatedAt = Now, UpdatedAt = Now });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Deleting_a_fragrance_removes_its_variants()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var brandId = $"del-house-{Guid.NewGuid():n}"[..24];
        var id = $"{brandId}--a";
        db.Brands.Add(new Brand { Id = brandId, Name = "Del", CreatedAt = Now, UpdatedAt = Now });
        db.FragrancesV2.Add(new FragranceV2 { Id = id, BrandId = brandId, Name = "A", CreatedAt = Now, UpdatedAt = Now, Variants = [new Variant { Id = $"{id}--v", FragranceId = id }] });
        await db.SaveChangesAsync();

        db.FragrancesV2.Remove(await db.FragrancesV2.SingleAsync(f => f.Id == id));
        await db.SaveChangesAsync();

        Assert.False(await db.Variants.AnyAsync(v => v.FragranceId == id));
    }

    private static Fragrance V1(string house, string name, bool withSource)
    {
        var id = $"{house}--{name}";
        return new Fragrance
        {
            Id = id, Name = name, House = house, HouseSlug = house, Year = 2020, Concentration = "Eau de Parfum",
            CreatedAt = Now, UpdatedAt = Now, Status = FragranceStatus.Published,
            Sources = withSource ? [new SourceRef { FragranceId = id, Source = "scento", SourceId = "1", Attribution = "Data: Scento", License = "on demand", FetchedAt = Now }] : [],
        };
    }

    [Fact]
    public async Task Migration_copies_v1_records_once_with_provenance_and_reports_unsourced_ones()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var quality = scope.ServiceProvider.GetRequiredService<Scentia.Contracts.ICatalogQuality>();
        var house = $"mig{Guid.NewGuid():n}"[..12];
        db.Fragrances.AddRange(V1(house, "sourced", true), V1(house, "orphan", false));
        await db.SaveChangesAsync();

        var first = await quality.MigrateToV2Async(CancellationToken.None);
        var second = await quality.MigrateToV2Async(CancellationToken.None);

        Assert.True(first.FragrancesAdded >= 2);
        Assert.Equal(0, second.FragrancesAdded);
        Assert.Equal(0, second.ProvenanceAdded);
        var variant = await db.Variants.SingleAsync(v => v.FragranceId == $"{house}--sourced");
        Assert.Equal("Eau de Parfum", variant.Concentration);
        Assert.Contains(await db.Provenances.Where(p => p.EntityId == $"{house}--sourced").Select(p => p.Field).ToListAsync(), f => f == "year");
        Assert.Empty(await db.Provenances.Where(p => p.EntityId == $"{house}--orphan").ToListAsync());

        var report = await quality.ReportAsync(CancellationToken.None);
        Assert.Contains($"{house}--orphan", report.WithoutSource);
        Assert.DoesNotContain($"{house}--sourced", report.WithoutSource);
        Assert.Equal(0, report.MissingInV2);
    }

    [Fact]
    public async Task Overlay_store_matches_v1_after_migration_and_hides_hidden_v2_records()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var quality = scope.ServiceProvider.GetRequiredService<Scentia.Contracts.ICatalogQuality>();
        var plain = scope.ServiceProvider.GetRequiredService<EfCatalogStore>();
        var overlay = new V2OverlayCatalogStore(plain, db);
        var house = $"ovl{Guid.NewGuid():n}"[..12];
        db.Fragrances.AddRange(V1(house, "alpha", true), V1(house, "beta", true));
        await db.SaveChangesAsync();
        await quality.MigrateToV2Async(CancellationToken.None);

        var ids = new[] { $"{house}--alpha", $"{house}--beta" };
        var before = await plain.GetManyAsync(ids, CancellationToken.None);
        var after = await overlay.GetManyAsync(ids, CancellationToken.None);
        foreach (var id in ids)
        {
            Assert.Equal(before[id].Name, after[id].Name);
            Assert.Equal(before[id].House, after[id].House);
            Assert.Equal(before[id].Year, after[id].Year);
            Assert.Equal(before[id].Status, after[id].Status);
        }

        var v2 = await db.FragrancesV2.SingleAsync(f => f.Id == $"{house}--beta");
        v2.Status = RecordStatus.Hidden;
        await db.SaveChangesAsync();

        Assert.NotNull(await overlay.GetPublishedAsync($"{house}--alpha", CancellationToken.None));
        Assert.Null(await overlay.GetPublishedAsync($"{house}--beta", CancellationToken.None));
    }

    [Fact]
    public async Task A_record_saved_by_ingestion_enters_v2_as_a_draft_with_provenance_and_is_still_shown()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var store = scope.ServiceProvider.GetRequiredService<EfCatalogStore>();
        var overlay = new V2OverlayCatalogStore(store, db);
        var house = $"ing{Guid.NewGuid():n}"[..12];

        await store.SaveAsync([V1(house, "fresh", true)], CancellationToken.None);

        var row = await db.FragrancesV2.AsNoTracking().SingleAsync(f => f.Id == $"{house}--fresh");
        Assert.Equal(RecordStatus.Draft, row.Status);
        Assert.NotEmpty(await db.Provenances.AsNoTracking().Where(p => p.EntityId == row.Id).ToListAsync());
        Assert.NotNull(await overlay.GetPublishedAsync(row.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Review_status_follows_the_allowed_transitions_only()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var review = scope.ServiceProvider.GetRequiredService<Scentia.Contracts.ICatalogReview>();
        var store = scope.ServiceProvider.GetRequiredService<EfCatalogStore>();
        var house = $"rev{Guid.NewGuid():n}"[..12];
        await store.SaveAsync([V1(house, "one", true)], CancellationToken.None);
        var id = $"{house}--one";

        Assert.Equal(Scentia.Contracts.ReviewOutcome.InvalidTransition, await review.SetStatusAsync(id, "published", CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.Ok, await review.SetStatusAsync(id, "in_review", CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.Ok, await review.SetStatusAsync(id, "published", CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.InvalidTransition, await review.SetStatusAsync(id, "draft", CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.InvalidTransition, await review.SetStatusAsync(id, "nonsense", CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.NotFound, await review.SetStatusAsync("nope--nope", "in_review", CancellationToken.None));
        Assert.Equal(RecordStatus.Published, (await db.FragrancesV2.AsNoTracking().SingleAsync(f => f.Id == id)).Status);
    }

    [Fact]
    public async Task Merge_moves_variants_and_provenance_hides_the_duplicate_and_keeps_its_id_working()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var review = scope.ServiceProvider.GetRequiredService<Scentia.Contracts.ICatalogReview>();
        var store = scope.ServiceProvider.GetRequiredService<EfCatalogStore>();
        var overlay = new V2OverlayCatalogStore(store, db);
        var house = $"mrg{Guid.NewGuid():n}"[..12];
        var keep = V1(house, "keep", true);
        var dup = V1(house, "dup", true);
        dup.Concentration = "Parfum";
        await store.SaveAsync([keep, dup], CancellationToken.None);

        Assert.Equal(Scentia.Contracts.ReviewOutcome.SameRecord, await review.MergeAsync(keep.Id, keep.Id, CancellationToken.None));
        Assert.Equal(Scentia.Contracts.ReviewOutcome.Ok, await review.MergeAsync(dup.Id, keep.Id, CancellationToken.None));

        Assert.Equal(2, await db.Variants.CountAsync(v => v.FragranceId == keep.Id));
        Assert.Equal(RecordStatus.Hidden, (await db.FragrancesV2.AsNoTracking().SingleAsync(f => f.Id == dup.Id)).Status);
        Assert.Equal(0, await db.Provenances.CountAsync(p => p.EntityId == dup.Id));
        var opened = await overlay.GetPublishedAsync(dup.Id, CancellationToken.None);
        Assert.Equal(keep.Id, opened?.Id);
    }

    [Fact]
    public async Task An_admin_edit_reaches_the_v2_row()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var store = scope.ServiceProvider.GetRequiredService<EfCatalogStore>();
        var admin = scope.ServiceProvider.GetRequiredService<Scentia.Contracts.ICatalogAdmin>();
        var house = $"edt{Guid.NewGuid():n}"[..12];
        await store.SaveAsync([V1(house, "plain", true)], CancellationToken.None);
        var id = $"{house}--plain";

        var result = await admin.UpdateAsync(id, new Scentia.Contracts.FragranceEdit("Plain Renamed", house, 2021, "Eau de Parfum", null, null, null, null), CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal("Plain Renamed", (await db.FragrancesV2.AsNoTracking().SingleAsync(f => f.Id == id)).Name);
        Assert.Equal(2021, (await db.FragrancesV2.AsNoTracking().SingleAsync(f => f.Id == id)).Year);
    }
}
