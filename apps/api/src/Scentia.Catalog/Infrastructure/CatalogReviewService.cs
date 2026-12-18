using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

public sealed class CatalogReviewService(CatalogDb db, TimeProvider clock) : ICatalogReview
{
    private static readonly Dictionary<RecordStatus, RecordStatus[]> Allowed = new()
    {
        [RecordStatus.Draft] = [RecordStatus.InReview, RecordStatus.Hidden],
        [RecordStatus.InReview] = [RecordStatus.Published, RecordStatus.Draft],
        [RecordStatus.Published] = [RecordStatus.Hidden],
        [RecordStatus.Hidden] = [RecordStatus.Draft],
    };

    public static string Name(RecordStatus s) => s switch
    {
        RecordStatus.InReview => "in_review",
        _ => s.ToString().ToLowerInvariant(),
    };

    public static bool TryParse(string? value, out RecordStatus status)
    {
        status = value switch
        {
            "draft" => RecordStatus.Draft,
            "in_review" => RecordStatus.InReview,
            "published" => RecordStatus.Published,
            "hidden" => RecordStatus.Hidden,
            _ => (RecordStatus)(-1),
        };
        return (int)status >= 0;
    }

    public async Task<PageOf<ReviewRow>> ListAsync(string status, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, 25);
        if (!TryParse(status, out var wanted)) return new PageOf<ReviewRow>([], page, pageSize, 0);
        var q = db.FragrancesV2.AsNoTracking().Where(f => f.Status == wanted);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(f => f.UpdatedAt).ThenBy(f => f.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(f => new { f.Id, f.Name, f.BrandId, f.UpdatedAt }).ToListAsync(ct);
        var brandIds = rows.Select(r => r.BrandId).Distinct().ToArray();
        var brands = await db.Brands.AsNoTracking().Where(b => brandIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return new PageOf<ReviewRow>(
            rows.Select(r => new ReviewRow(r.Id, r.Name, brands.GetValueOrDefault(r.BrandId, r.BrandId), Name(wanted), r.UpdatedAt)).ToList(),
            page, pageSize, total);
    }

    public async Task<ReviewOutcome> SetStatusAsync(string id, string target, CancellationToken ct)
    {
        if (!TryParse(target, out var next)) return ReviewOutcome.InvalidTransition;
        var f = await db.FragrancesV2.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return ReviewOutcome.NotFound;
        if (!Allowed[f.Status].Contains(next)) return ReviewOutcome.InvalidTransition;
        f.Status = next;
        f.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ReviewOutcome.Ok;
    }

    public async Task<ReviewOutcome> MergeAsync(string duplicateId, string targetId, CancellationToken ct)
    {
        if (duplicateId == targetId) return ReviewOutcome.SameRecord;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var dup = await db.FragrancesV2.Include(f => f.Variants).SingleOrDefaultAsync(x => x.Id == duplicateId, ct);
        var target = await db.FragrancesV2.Include(f => f.Variants).SingleOrDefaultAsync(x => x.Id == targetId, ct);
        if (dup is null || target is null) return ReviewOutcome.NotFound;
        if (await db.Aliases.AnyAsync(a => a.FromId == targetId, ct)) return ReviewOutcome.InvalidTransition;

        var now = clock.GetUtcNow();
        foreach (var variant in dup.Variants.ToList())
        {
            var sameKind = target.Variants.Any(v => v.Concentration == variant.Concentration && v.Edition == variant.Edition);
            if (sameKind)
            {
                db.Variants.Remove(variant);
            }
            else
            {
                variant.FragranceId = target.Id;
                target.Variants.Add(variant);
            }
        }

        foreach (var p in await db.Provenances.Where(p => p.Entity == "fragrance" && p.EntityId == duplicateId).ToListAsync(ct))
        {
            p.EntityId = targetId;
        }

        // Anything that already pointed at the duplicate now points at the target.
        foreach (var a in await db.Aliases.Where(a => a.IntoId == duplicateId).ToListAsync(ct)) a.IntoId = targetId;
        db.Aliases.Add(new FragranceAlias { FromId = duplicateId, IntoId = targetId, CreatedAt = now });
        dup.Status = RecordStatus.Hidden;
        dup.UpdatedAt = now;
        target.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ReviewOutcome.Ok;
    }
}
