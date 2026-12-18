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
}
