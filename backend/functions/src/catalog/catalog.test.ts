import { toCatalog, mergeFragrance } from './merge';
import { rankFragrances } from './rank';
import { CatalogFragrance, RawFragrance } from './types';

const T1 = '2026-11-01T00:00:00.000Z';
const T2 = '2026-11-25T00:00:00.000Z';

function raw(over: Partial<RawFragrance> = {}): RawFragrance {
  return {
    source: 'scento',
    sourceId: 'tom-ford-oud-wood',
    url: 'https://www.scento.com/perfumes/tom-ford-oud-wood',
    name: 'Oud Wood',
    house: 'Tom Ford',
    notes: { top: ['Rosewood', 'Cardamom'], heart: ['Agarwood', 'Sandalwood'], base: ['Tonka Bean', 'Vanilla', 'Amber'], untiered: [] },
    ...over,
  };
}

describe('toCatalog', () => {
  test('normalizes notes to ids, builds a stable id and records the source', () => {
    const c = toCatalog(raw(), T1);
    expect(c.id).toBe('tom-ford--oud-wood');
    expect(c.notes).toEqual({ top: ['rosewood', 'cardamom'], heart: ['oud', 'sandalwood'], base: ['tonka-bean', 'vanilla', 'amber'], untiered: [] });
    expect(c.noteIds).toEqual(['rosewood', 'cardamom', 'oud', 'sandalwood', 'tonka-bean', 'vanilla', 'amber']);
    expect(c.sources).toEqual([expect.objectContaining({ source: 'scento', sourceId: 'tom-ford-oud-wood', fetchedAt: T1 })]);
    expect(c.sources[0].attribution).toMatch(/Scento/);
    expect(c.status).toBe('published');
    expect(c.saveCount).toBe(0);
  });

  test('keeps unknown note names aside instead of guessing', () => {
    const c = toCatalog(raw({ notes: { top: ['Szechuan Mystery'], heart: [], base: ['Vanilla'], untiered: [] } }), T1);
    expect(c.noteIds).toEqual(['vanilla']);
    expect(c.unmappedNotes).toEqual(['Szechuan Mystery']);
  });

  test('never invents missing fields', () => {
    const c = toCatalog(raw(), T1);
    expect(c.year).toBeUndefined();
    expect(c.description).toBeUndefined();
    expect(c.accords).toEqual([]);
  });
});

describe('mergeFragrance', () => {
  const base = toCatalog(raw(), T1);

  test('with no existing record, returns the incoming one', () => {
    expect(mergeFragrance(null, base)).toEqual(base);
  });

  test('a second source is added, not duplicated; same source updates fetchedAt', () => {
    const pp = toCatalog(raw({ source: 'perfumepicks', sourceId: 'pp-123', url: undefined }), T2);
    const merged = mergeFragrance(base, pp);
    expect(merged.sources.map((s) => s.source)).toEqual(['scento', 'perfumepicks']);

    const again = mergeFragrance(merged, toCatalog(raw(), T2));
    expect(again.sources).toHaveLength(2);
    expect(again.sources.find((s) => s.source === 'scento')!.fetchedAt).toBe(T2);
  });

  test('existing scalar fields win; missing ones are filled', () => {
    const existing: CatalogFragrance = { ...base, year: 2007 };
    const incoming = toCatalog(raw({ source: 'perfumepicks', sourceId: 'x', year: 2008, gender: 'unisex', perfumers: ['Richard Herpin'] }), T2);
    const merged = mergeFragrance(existing, incoming);
    expect(merged.year).toBe(2007);
    expect(merged.gender).toBe('unisex');
    expect(merged.perfumers).toEqual(['Richard Herpin']);
  });

  test('the note pyramid with more information wins as a whole (tiers are never mixed)', () => {
    const thin = toCatalog(raw({ notes: { top: [], heart: [], base: [], untiered: ['Oud', 'Rose'] } }), T1);
    const rich = toCatalog(raw({ source: 'perfumepicks', sourceId: 'x' }), T2);
    expect(mergeFragrance(thin, rich).notes).toEqual(rich.notes);
    expect(mergeFragrance(rich, thin).notes).toEqual(rich.notes);
  });

  test('status, saveCount and id of the existing record are kept', () => {
    const existing: CatalogFragrance = { ...base, status: 'hidden', saveCount: 12 };
    const merged = mergeFragrance(existing, toCatalog(raw(), T2));
    expect(merged.status).toBe('hidden');
    expect(merged.saveCount).toBe(12);
  });

  test('refuses to merge two different fragrances', () => {
    const other = toCatalog(raw({ name: 'Tobacco Vanille', sourceId: 'tv' }), T2);
    expect(() => mergeFragrance(base, other)).toThrow();
  });
});

describe('rankFragrances', () => {
  const mk = (name: string, noteIds: string[], over: Partial<CatalogFragrance> = {}): CatalogFragrance => ({
    ...toCatalog(raw({ name, sourceId: name, notes: { top: [], heart: [], base: [], untiered: [] } }), T1),
    noteIds,
    ...over,
  });

  test('more exact note matches rank higher', () => {
    const ranked = rankFragrances(
      [mk('A', ['rose']), mk('B', ['rose', 'oud']), mk('C', ['vanilla'])],
      { noteIds: ['rose', 'oud'], preference: 'both' },
    );
    expect(ranked.map((r) => r.fragrance.name)).toEqual(['B', 'A']);
    expect(ranked[0].matchedNoteIds).toEqual(['rose', 'oud']);
  });

  test('same-family notes count for a little, but less than an exact match', () => {
    // jasmine is floral like rose; vanilla is not
    const ranked = rankFragrances(
      [mk('Floral', ['jasmine']), mk('Exact', ['rose']), mk('Other', ['vanilla'])],
      { noteIds: ['rose'], preference: 'both' },
    );
    expect(ranked.map((r) => r.fragrance.name)).toEqual(['Exact', 'Floral']);
    expect(ranked[0].score).toBeGreaterThan(ranked[1].score);
  });

  test('hidden records are never returned', () => {
    const ranked = rankFragrances([mk('Hidden', ['rose'], { status: 'hidden' })], { noteIds: ['rose'], preference: 'both' });
    expect(ranked).toEqual([]);
  });

  test('niche/designer filter excludes only records known to be the other kind', () => {
    const ranked = rankFragrances(
      [mk('N', ['rose'], { category: 'niche' }), mk('D', ['rose'], { category: 'designer' }), mk('U', ['rose'])],
      { noteIds: ['rose'], preference: 'niche' },
    );
    expect(ranked.map((r) => r.fragrance.name).sort()).toEqual(['N', 'U']);
  });

  test('ties are broken by popularity, then name (stable output)', () => {
    const ranked = rankFragrances(
      [mk('Zeta', ['rose']), mk('Alpha', ['rose']), mk('Popular', ['rose'], { saveCount: 50 })],
      { noteIds: ['rose'], preference: 'both' },
    );
    expect(ranked.map((r) => r.fragrance.name)).toEqual(['Popular', 'Alpha', 'Zeta']);
  });

  test('score is between 0 and 1', () => {
    const ranked = rankFragrances([mk('B', ['rose', 'oud'])], { noteIds: ['rose', 'oud'], preference: 'both' });
    expect(ranked[0].score).toBe(1);
  });
});
