using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public sealed class SearchOptions
{
    public int MinLocalResults { get; set; } = 6;
    public int MaxResults { get; set; } = 10;
    public int MaxSourceCalls { get; set; } = 3;
    public int PerCallLimit { get; set; } = 8;
    public int CacheDays { get; set; } = 7;
    /// <summary>Stop asking sources after this long; the visitor gets what we have.</summary>
    public int SourceDeadlineSeconds { get; set; } = 25;
}

public sealed record SearchResult(IReadOnlyList<RankedFragrance> Results, bool Enriched);

/// <summary>Our catalog first; external sources only when it is thin, and only for what the visitor asked.</summary>
public sealed class SearchService(
    ICatalogStore store,
    IEnumerable<ISourceAdapter> adapters,
    IOptions<SearchOptions> options,
    TimeProvider clock,
    ILogger<SearchService> logger)
{
    private static readonly NoteVocabulary Vocabulary = NoteVocabulary.Default;

    /// <summary>The note groups we ask sources about: all picked notes (at most 4), then the first two alone.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> SourceQueries(IReadOnlyList<string> noteIds)
    {
        var names = noteIds.Select(id => Vocabulary.Find(id)?.En).Where(n => n is not null).Cast<string>().ToList();
        var groups = new List<IReadOnlyList<string>>();
        if (names.Count > 0) groups.Add(names.Take(4).ToList());
        if (names.Count > 1) groups.AddRange(names.Take(2).Select(n => (IReadOnlyList<string>)[n]));
        return groups;
    }

    public static string CacheKey(string source, IEnumerable<string> notes) =>
        $"{source}:notes:{string.Join('|', notes.Select(n => n.ToLowerInvariant()).Order(StringComparer.Ordinal))}";

    public Task<SearchResult> SearchAsync(IReadOnlyList<string> noteIds, Preference preference, CancellationToken ct) =>
        SearchAsync(new SearchCriteria(noteIds, preference), ct);

    public async Task<SearchResult> SearchAsync(SearchCriteria criteria, CancellationToken ct)
    {
        var noteIds = criteria.NoteIds.ToList();
        var o = options.Value;
        var local = await store.FindByNotesAsync(noteIds, 500, ct);
        var ranked = Ranker.Rank(local, criteria, Vocabulary);
        if (ranked.Count >= o.MinLocalResults)
        {
            return new SearchResult(ranked.Take(o.MaxResults).ToList(), false);
        }

        var now = clock.GetUtcNow();
        var incoming = new Dictionary<string, Fragrance>();
        var cachedIds = new HashSet<string>();
        var calls = 0;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(o.SourceDeadlineSeconds));

        try
        {
            foreach (var group in SourceQueries(noteIds))
            {
                foreach (var adapter in adapters)
                {
                    var key = CacheKey(adapter.Id, group);
                    var cached = await store.CacheGetAsync(key, now, deadline.Token);
                    if (cached is not null)
                    {
                        foreach (var id in cached) cachedIds.Add(id);
                        continue;
                    }

                    if (calls >= o.MaxSourceCalls) goto done;
                    calls++;
                    try
                    {
                        var raws = await adapter.SearchByNotesAsync(group, o.PerCallLimit, deadline.Token);
                        var ids = new List<string>();
                        foreach (var raw in raws)
                        {
                            var rec = FragranceFactory.ToFragrance(raw, Vocabulary, now);
                            if (rec is null || rec.Notes.Count == 0) continue; // nothing we can match on
                            incoming[rec.Id] = FragranceFactory.Merge(incoming.GetValueOrDefault(rec.Id), rec);
                            ids.Add(rec.Id);
                        }

                        await store.CacheSetAsync(key, ids, now.AddDays(o.CacheDays), deadline.Token);
                    }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
                    {
                        goto done; // our own deadline
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        // A source being down must never break search: note it and carry on with what we have.
                        logger.LogWarning("Source {Source} failed: {Error}", adapter.Id, ex.GetType().Name);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // deadline hit while reading the cache; continue with what we have
        }

        done:
        if (incoming.Count == 0 && cachedIds.Count == 0)
        {
            return new SearchResult(ranked.Take(o.MaxResults).ToList(), calls > 0);
        }

        var existing = await store.GetManyAsync(incoming.Keys.Concat(cachedIds).Distinct().ToList(), ct);
        var toSave = new List<Fragrance>();
        foreach (var (id, rec) in incoming)
        {
            var merged = FragranceFactory.Merge(existing.GetValueOrDefault(id), rec);
            existing[id] = merged;
            toSave.Add(merged);
        }

        try
        {
            if (toSave.Count > 0) await store.SaveAsync(toSave, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Not being able to remember the answer must not cost the visitor the answer.
            logger.LogWarning("Could not store source results: {Error}", ex.GetType().Name);
        }

        var byId = local.ToDictionary(f => f.Id);
        foreach (var (id, f) in existing) byId[id] = f;
        ranked = Ranker.Rank(byId.Values, criteria, Vocabulary);
        return new SearchResult(ranked.Take(o.MaxResults).ToList(), calls > 0);
    }
}
