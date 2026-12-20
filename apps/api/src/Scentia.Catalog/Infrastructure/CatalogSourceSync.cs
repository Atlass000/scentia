using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure.Sources;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>
/// Nightly job <c>catalog-source-sync</c>: asks each open source for records changed since the last run and writes them to staging.
/// It never publishes; an admin approves every record. Off unless <c>Catalog:SourceSync:Enabled</c> is true. One failing source does not stop the others.
/// </summary>
public sealed class CatalogSourceSync(
    CatalogDb db, CatalogStaging staging, IEnumerable<ICatalogSource> sources, IOptions<SourceSyncOptions> options, ILogger<CatalogSourceSync> log) : IRetentionTask
{
    public const string JobName = "catalog-source-sync";

    public string Name => JobName;

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return 0;
        var limit = Math.Clamp(options.Value.MaxPerSource, 1, 1000);
        var added = 0;
        foreach (var source in sources.Where(s => options.Value.IsListed(s.Id)))
        {
            try
            {
                var state = await db.SourceSyncStates.FirstOrDefaultAsync(s => s.Source == source.Id, cancellationToken);
                var batch = await source.FetchChangedSinceAsync(state?.Cursor, limit, cancellationToken);
                // Whatever the source says its id is, rows are stored under the source we asked.
                var records = batch.Records.Where(r => r.Source == source.Id).Take(limit).ToList();
                var result = await staging.IngestAsync(records, cancellationToken);
                if (state is null) db.SourceSyncStates.Add(state = new SourceSyncState { Source = source.Id });
                state.Cursor = batch.NextCursor ?? state.Cursor;
                state.LastRunAt = now;
                (state.LastAdded, state.LastDuplicates, state.LastBlocked, state.LastInvalid) = (result.Added, result.Duplicates, result.Blocked, result.Invalid);
                await db.SaveChangesAsync(cancellationToken);
                added += result.Added;
                log.LogInformation("Source {Source}: {Added} staged, {Duplicates} duplicates, {Blocked} blocked, {Invalid} invalid", source.Id, result.Added, result.Duplicates, result.Blocked, result.Invalid);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                log.LogError(ex, "Source {Source} failed; staging is unchanged for it", source.Id);
            }
        }

        return added;
    }
}
