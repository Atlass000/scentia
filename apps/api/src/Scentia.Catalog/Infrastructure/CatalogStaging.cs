using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scentia.Catalog.Infrastructure.Sources;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

public sealed record IngestResult(int Added, int Duplicates, int Blocked, int Invalid);

/// <summary>
/// Staging for records from open sources (design 2026-12-20): <see cref="IngestAsync"/> only writes pending rows, never catalog rows.
/// An admin approves or rejects each row; approving creates an unreviewed (draft) catalog fragrance with provenance.
/// </summary>
public sealed class CatalogStaging(CatalogDb db, TimeProvider clock, PhotoDownloader photos, ILogger<CatalogStaging> log) : ICatalogStaging
{
    public const int MaxPageSize = 100;

    /// <summary>
    /// Adds new candidates as pending. Skipped without an error: invalid ones, ones already staged (same source id, or same normalised brand and name),
    /// ones already in the catalog, and ones an admin rejected before (rejection memory).
    /// </summary>
    public Task<IngestResult> IngestAsync(IEnumerable<CandidateRecord> records, CancellationToken ct) => IngestAsync(records, allowPermission: false, ct);

    public async Task<IngestResult> IngestAsync(IEnumerable<CandidateRecord> records, bool allowPermission, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var clean = new List<CleanCandidate>();
        int invalid = 0, duplicates = 0;
        foreach (var raw in records)
        {
            var (verdict, c) = CandidateRules.Check(raw, now, allowPermission);
            if (verdict != CandidateVerdict.Ok) invalid++;
            else clean.Add(c!);
        }

        // Same batch twice: the first one wins.
        var unique = new List<CleanCandidate>();
        var batchIds = new HashSet<string>();
        var batchKeys = new HashSet<string>();
        foreach (var c in clean)
        {
            if (!batchIds.Add(c.Source + "|" + c.SourceId) || !batchKeys.Add(c.NameKey)) duplicates++;
            else unique.Add(c);
        }

        var keys = unique.Select(c => c.NameKey).ToList();
        var sourceIds = unique.Select(c => c.SourceId).ToList();
        var staged = await db.StagedCandidates.AsNoTracking()
            .Where(s => keys.Contains(s.NameKey) || sourceIds.Contains(s.SourceId))
            .Select(s => new { s.Source, s.SourceId, s.NameKey, s.Status }).ToListAsync(ct);
        var stagedIds = staged.Select(s => s.Source + "|" + s.SourceId).ToHashSet();
        var rejectedKeys = staged.Where(s => s.Status == StagingStatus.Rejected).Select(s => s.NameKey).ToHashSet();
        var stagedKeys = staged.Select(s => s.NameKey).ToHashSet();

        var catalogIds = unique.Select(c => FragranceFactory.IdFor(c.Brand, c.Name)).ToList();
        var inCatalogIds = (await db.Fragrances.Where(f => catalogIds.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct))
            .Concat(await db.FragrancesV2.Where(f => catalogIds.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct))
            .Concat(await db.Aliases.Where(a => catalogIds.Contains(a.FromId)).Select(a => a.FromId).ToListAsync(ct)).ToHashSet();
        var inCatalogKeys = (await db.FragranceKeysAsync(keys, ct));
        var inCatalogSources = (await db.FragranceSources.Where(s => sourceIds.Contains(s.SourceId)).Select(s => s.Source + "|" + s.SourceId).ToListAsync(ct)).ToHashSet();

        int added = 0, blocked = 0;
        foreach (var c in unique)
        {
            var id = c.Source + "|" + c.SourceId;
            if (rejectedKeys.Contains(c.NameKey) || staged.Any(s => s.Status == StagingStatus.Rejected && s.Source == c.Source && s.SourceId == c.SourceId)) { blocked++; continue; }
            if (stagedIds.Contains(id) || stagedKeys.Contains(c.NameKey) || inCatalogIds.Contains(FragranceFactory.IdFor(c.Brand, c.Name)) || inCatalogKeys.Contains(c.NameKey) || inCatalogSources.Contains(id)) { duplicates++; continue; }
            db.StagedCandidates.Add(new StagedCandidate
            {
                Id = Guid.NewGuid(), Source = c.Source, SourceId = c.SourceId, Name = c.Name, Brand = c.Brand, Year = c.Year, NameKey = c.NameKey,
                Url = c.Url, Licence = c.Licence, Author = c.Author, RetrievedAt = c.RetrievedAt, CreatedAt = now, Status = StagingStatus.Pending,
                PhotoUrl = c.Photo?.Url, PhotoLicence = c.Photo?.Licence, PhotoAuthor = c.Photo?.Author, PhotoSourceUrl = c.Photo?.SourceUrl,
            });
            added++;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two runs raced on the same record; the unique index kept one copy. Count it as nothing added and let the next run retry.
            db.ChangeTracker.Clear();
            return new IngestResult(0, duplicates + added, blocked, invalid);
        }

        return new IngestResult(added, duplicates, blocked, invalid);
    }

    public async Task<CsvImportResult> ImportCsvAsync(string label, string csv, bool permissionConfirmed, CancellationToken ct)
    {
        var parsed = CsvCatalogImport.Parse(label, csv, clock.GetUtcNow());
        if (!parsed.Ok) return new CsvImportResult(false, parsed.Error, 0, 0, 0, 0, 0, []);
        // Rows that say "permission" are refused unless the admin confirmed it for this file (the check inside needs the same flag).
        var result = await IngestAsync(parsed.Records, permissionConfirmed, ct);
        var rowIssues = parsed.Issues.Select(i => new StagingImportIssue(i.Line, i.Reason)).ToList();
        return new CsvImportResult(true, null, parsed.Rows, result.Added, result.Duplicates, result.Blocked, result.Invalid + parsed.Skipped, rowIssues);
    }

    public async Task<StagingPage> ListAsync(string? status, int page, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(page, 1);
        var query = db.StagedCandidates.AsNoTracking().AsQueryable();
        if (StagingStatus.IsValid(status)) query = query.Where(s => s.Status == status);
        var total = await query.CountAsync(ct);
        var pending = await db.StagedCandidates.CountAsync(s => s.Status == StagingStatus.Pending, ct);
        var rows = await query.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new StagingPage(rows.Select(ToRow).ToList(), page, pageSize, total, pending);
    }

    public async Task<StagingDecision> ApproveAsync(Guid id, Guid adminId, CancellationToken ct)
    {
        var row = await db.StagedCandidates.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null) return new StagingDecision(StagingOutcome.NotFound, null);
        if (row.Status != StagingStatus.Pending) return new StagingDecision(StagingOutcome.Conflict, null);

        var now = clock.GetUtcNow();
        var fragranceId = FragranceFactory.IdFor(row.Brand, row.Name);
        if (fragranceId.Length > FragranceFactory.MaxIdLength || fragranceId.StartsWith("--", StringComparison.Ordinal) || fragranceId.EndsWith("--", StringComparison.Ordinal))
            return new StagingDecision(StagingOutcome.Conflict, null);
        if (await db.Fragrances.AnyAsync(f => f.Id == fragranceId, ct) || await db.FragrancesV2.AnyAsync(f => f.Id == fragranceId, ct)
            || await db.Aliases.AnyAsync(a => a.FromId == fragranceId, ct))
            return new StagingDecision(StagingOutcome.Conflict, null); // someone added it since the row was staged

        var houseSlug = TextNormalizer.Slugify(row.Brand);
        var (attribution, licence) = (AttributionOf(row), row.Licence);
        var fragrance = new Fragrance
        {
            Id = fragranceId, Name = row.Name, House = row.Brand, HouseSlug = houseSlug, Year = row.Year,
            Status = FragranceStatus.Published, CreatedAt = now, UpdatedAt = now,
            PhotoUrl = row.PhotoUrl, PhotoLicence = row.PhotoLicence, PhotoAuthor = row.PhotoAuthor, PhotoSourceUrl = row.PhotoSourceUrl,
            Sources = [new SourceRef { FragranceId = fragranceId, Source = row.Source, SourceId = row.SourceId, Url = row.Url, Attribution = attribution, License = licence, FetchedAt = row.RetrievedAt }],
        };

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Fragrances.Add(fragrance);
        await db.SaveChangesAsync(ct);
        // Enters the v2 tables as a draft: listed in browse as "not reviewed yet", not in the sitemap, until an admin reviews it.
        await V2Mirror.AddMissingAsync(db, [fragrance], now, RecordStatus.Draft, ct);
        if (row.PhotoUrl is not null)
        {
            db.Provenances.Add(new Provenance
            {
                Entity = "fragrance", EntityId = fragranceId, Field = "photo", Source = "commons", SourceId = null, Url = row.PhotoSourceUrl,
                License = row.PhotoLicence ?? "", FetchedAt = row.RetrievedAt,
            });
        }

        row.Status = StagingStatus.Approved;
        row.DecidedBy = adminId;
        row.DecidedAt = now;
        row.FragranceId = fragranceId;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        // The photo is copied once, after the record is saved. A failed download never undoes the approval: the page shows the drawn scene.
        if (row.PhotoUrl is not null && !await photos.DownloadAsync(fragranceId, row.PhotoUrl, ct))
            log.LogWarning("Approved {FragranceId} without a stored photo", fragranceId);
        return new StagingDecision(StagingOutcome.Ok, fragranceId);
    }

    public async Task<StagingDecision> RejectAsync(Guid id, Guid adminId, CancellationToken ct)
    {
        var row = await db.StagedCandidates.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null) return new StagingDecision(StagingOutcome.NotFound, null);
        if (row.Status != StagingStatus.Pending) return new StagingDecision(StagingOutcome.Conflict, null);
        row.Status = StagingStatus.Rejected;
        row.DecidedBy = adminId;
        row.DecidedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return new StagingDecision(StagingOutcome.Ok, null);
    }

    private static string AttributionOf(StagedCandidate row) => row.Source switch
    {
        "wikidata" => "Data: Wikidata (wikidata.org)",
        _ => "Data: " + row.Source,
    };

    private static StagingRow ToRow(StagedCandidate s) => new(
        s.Id, s.Name, s.Brand, s.Year, s.Source, s.SourceId, s.Url, s.Licence, s.Author, s.RetrievedAt,
        s.PhotoUrl is null ? null : new StagingPhoto(s.PhotoUrl, s.PhotoLicence ?? "", s.PhotoAuthor, s.PhotoSourceUrl),
        s.Status, s.CreatedAt, s.DecidedAt, s.FragranceId);
}

internal static class StagingDbExtensions
{
    /// <summary>Normalised "brand name" keys that already belong to a catalog fragrance (v2 search key).</summary>
    public static async Task<HashSet<string>> FragranceKeysAsync(this CatalogDb db, List<string> keys, CancellationToken ct) =>
        (await db.FragrancesV2.Where(f => keys.Contains(f.SearchKey)).Select(f => f.SearchKey).ToListAsync(ct)).ToHashSet();
}
