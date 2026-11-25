import { cacheKey, MAX_SOURCE_CALLS, searchCatalog, SearchDeps, sourceQueries } from './search';
import { toCatalog } from './merge';
import { SourceAdapter } from './sources/types';
import { CatalogFragrance, RawFragrance } from './types';

jest.mock('firebase-functions/logger', () => ({ warn: jest.fn(), info: jest.fn(), error: jest.fn() }));

const NOW = new Date('2026-11-25T10:00:00Z');

function raw(name: string, notes: string[], source: RawFragrance['source'] = 'scento'): RawFragrance {
  return { source, sourceId: name.toLowerCase(), name, house: 'House', notes: { top: notes, heart: [], base: [], untiered: [] } };
}

function makeDeps(opts: { local?: CatalogFragrance[]; adapters?: SourceAdapter[]; cache?: Map<string, string[]>; stored?: Map<string, CatalogFragrance> } = {}) {
  const stored = opts.stored ?? new Map<string, CatalogFragrance>();
  const cache = opts.cache ?? new Map<string, string[]>();
  const saved: CatalogFragrance[] = [];
  const deps: SearchDeps = {
    findByNoteIds: async () => opts.local ?? [],
    getMany: async (ids) => new Map(ids.filter((id) => stored.has(id)).map((id) => [id, stored.get(id)!])),
    save: async (records) => { saved.push(...records); records.forEach((r) => stored.set(r.id, r)); },
    cacheGet: async (k) => cache.get(k) ?? null,
    cacheSet: async (k, ids) => { cache.set(k, ids); },
    adapters: opts.adapters ?? [],
    now: () => NOW,
  };
  return { deps, saved, cache, stored };
}

function adapter(id: SourceAdapter['id'], results: RawFragrance[] | Error): SourceAdapter & { calls: string[][] } {
  const calls: string[][] = [];
  return {
    id,
    calls,
    searchByNotes: async (notes) => { calls.push(notes); if (results instanceof Error) throw results; return results; },
    searchByName: async () => [],
    get: async () => null,
  };
}

describe('sourceQueries', () => {
  test('asks for all picked notes together (max 4), then the first two alone', () => {
    expect(sourceQueries(['rose', 'oud', 'vanilla', 'amber', 'musk'])).toEqual([
      ['Rose', 'Oud', 'Vanilla', 'Amber'], ['Rose'], ['Oud'],
    ]);
    expect(sourceQueries(['rose'])).toEqual([['Rose']]);
  });
});

describe('searchCatalog', () => {
  test('enough local results: sources are not contacted', async () => {
    const local = Array.from({ length: 7 }, (_, i) => toCatalog(raw(`L${i}`, ['Rose']), NOW.toISOString()));
    const src = adapter('scento', [raw('X', ['Rose'])]);
    const { deps } = makeDeps({ local, adapters: [src] });
    const res = await searchCatalog(deps, { noteIds: ['rose'], preference: 'both' });
    expect(src.calls).toEqual([]);
    expect(res.enriched).toBe(false);
    expect(res.results).toHaveLength(7);
  });

  test('thin catalog: asks sources, saves what they return, and ranks it', async () => {
    const src = adapter('scento', [raw('Oud Rose', ['Rose', 'Agarwood']), raw('Just Rose', ['Rose'])]);
    const { deps, saved } = makeDeps({ adapters: [src] });
    const res = await searchCatalog(deps, { noteIds: ['rose', 'oud'], preference: 'both' });
    expect(src.calls[0]).toEqual(['Rose', 'Oud']);
    expect(saved.map((s) => s.name).sort()).toEqual(['Just Rose', 'Oud Rose']);
    expect(res.enriched).toBe(true);
    expect(res.results[0].fragrance.name).toBe('Oud Rose');
  });

  test('the same question is answered from cache for 7 days (no second source call)', async () => {
    const src = adapter('scento', [raw('Oud Rose', ['Rose', 'Oud'])]);
    const shared = makeDeps({ adapters: [src] });
    await searchCatalog(shared.deps, { noteIds: ['rose', 'oud'], preference: 'both' });
    const callsAfterFirst = src.calls.length;
    const res = await searchCatalog(shared.deps, { noteIds: ['rose', 'oud'], preference: 'both' });
    expect(src.calls.length).toBe(callsAfterFirst);
    expect(res.results.map((r) => r.fragrance.name)).toContain('Oud Rose');
  });

  test('a failing source does not break the search', async () => {
    const broken = adapter('perfumepicks', new Error('ECONNRESET'));
    const ok = adapter('scento', [raw('Rose One', ['Rose'])]);
    const { deps } = makeDeps({ adapters: [broken, ok] });
    const res = await searchCatalog(deps, { noteIds: ['rose'], preference: 'both' });
    expect(res.results.map((r) => r.fragrance.name)).toEqual(['Rose One']);
  });

  test('source records merge into existing catalog records instead of replacing them', async () => {
    const existing = { ...toCatalog(raw('Oud Rose', ['Rose', 'Oud']), '2026-10-01T00:00:00Z'), saveCount: 9 };
    const stored = new Map([[existing.id, existing]]);
    const pp = adapter('perfumepicks', [raw('Oud Rose', ['Rose', 'Oud', 'Saffron'], 'perfumepicks')]);
    const { deps, saved } = makeDeps({ adapters: [pp], stored });
    await searchCatalog(deps, { noteIds: ['rose', 'oud'], preference: 'both' });
    const merged = saved.find((s) => s.id === existing.id)!;
    expect(merged.saveCount).toBe(9);
    expect(merged.sources.map((s) => s.source)).toEqual(['scento', 'perfumepicks']);
  });

  test(`never makes more than ${MAX_SOURCE_CALLS} source calls per search`, async () => {
    const srcs = ['scento', 'perfumepicks', 'scento', 'perfumepicks'].map((id) => adapter(id as SourceAdapter['id'], []));
    const { deps } = makeDeps({ adapters: srcs });
    await searchCatalog(deps, { noteIds: ['rose', 'oud', 'amber'], preference: 'both' });
    expect(srcs.reduce((n, s) => n + s.calls.length, 0)).toBeLessThanOrEqual(MAX_SOURCE_CALLS);
  });

  test('records without any known note are not saved', async () => {
    const src = adapter('scento', [raw('Mystery', ['Unknown Thing'])]);
    const { deps, saved } = makeDeps({ adapters: [src] });
    await searchCatalog(deps, { noteIds: ['rose'], preference: 'both' });
    expect(saved).toEqual([]);
  });

  test('cache keys ignore note order and case', () => {
    expect(cacheKey('scento', ['Oud', 'rose'])).toBe(cacheKey('scento', ['Rose', 'oud']));
  });
});
