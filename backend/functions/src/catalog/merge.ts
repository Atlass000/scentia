// Turning source records into catalog records, and combining records from
// several sources. Pure functions: unit-tested in catalog.test.ts.
import { canonicalHouse, catalogIdFor, cleanName, noteIdsFor } from './normalize';
import { CatalogFragrance, NotePyramid, RawFragrance, SOURCE_TERMS, SourceRef } from './types';

const TIERS = ['top', 'heart', 'base', 'untiered'] as const;

function pyramidIds(notes: NotePyramid): { pyramid: NotePyramid; noteIds: string[]; unmapped: string[] } {
  const pyramid: NotePyramid = { top: [], heart: [], base: [], untiered: [] };
  const noteIds: string[] = [];
  const unmapped: string[] = [];
  for (const tier of TIERS) {
    const { ids, unknown } = noteIdsFor(notes[tier] ?? []);
    pyramid[tier] = ids;
    for (const id of ids) if (!noteIds.includes(id)) noteIds.push(id);
    for (const u of unknown) if (!unmapped.includes(u)) unmapped.push(u);
  }
  return { pyramid, noteIds, unmapped };
}

/** Normalizes one source record. Fields the source does not give stay undefined. */
export function toCatalog(raw: RawFragrance, fetchedAt: string): CatalogFragrance {
  const house = canonicalHouse(raw.house);
  const { pyramid, noteIds, unmapped } = pyramidIds(raw.notes);
  const terms = SOURCE_TERMS[raw.source];
  const source: SourceRef = {
    source: raw.source,
    sourceId: raw.sourceId,
    ...(raw.url ? { url: raw.url } : {}),
    attribution: terms.attribution,
    license: terms.license,
    fetchedAt,
  };
  const record: CatalogFragrance = {
    id: catalogIdFor(house, raw.name),
    name: cleanName(raw.name, house),
    house,
    perfumers: raw.perfumers ?? [],
    notes: pyramid,
    noteIds,
    unmappedNotes: unmapped,
    accords: raw.accords ?? [],
    sources: [source],
    status: 'published',
    saveCount: 0,
  };
  if (raw.year) record.year = raw.year;
  if (raw.concentration) record.concentration = raw.concentration;
  if (raw.gender) record.gender = raw.gender;
  if (raw.category) record.category = raw.category;
  if (raw.family) record.family = raw.family;
  if (raw.description) record.description = raw.description;
  return record;
}

function pyramidSize(p: NotePyramid): { tiered: number; total: number } {
  const tiered = p.top.length + p.heart.length + p.base.length;
  return { tiered, total: tiered + p.untiered.length };
}

/** True if `b`'s pyramid carries more information than `a`'s (tiered notes count most). */
function richer(a: NotePyramid, b: NotePyramid): boolean {
  const sa = pyramidSize(a);
  const sb = pyramidSize(b);
  return sb.tiered > sa.tiered || (sb.tiered === sa.tiered && sb.total > sa.total);
}

/**
 * Combines an incoming source record with the existing catalog record.
 * Existing values win, gaps are filled, the richer note pyramid wins as a whole,
 * sources are unioned. Nothing is invented.
 */
export function mergeFragrance(existing: CatalogFragrance | null, incoming: CatalogFragrance): CatalogFragrance {
  if (!existing) return incoming;
  if (existing.id !== incoming.id) {
    throw new Error(`Cannot merge different fragrances: ${existing.id} vs ${incoming.id}`);
  }

  const useIncomingNotes = richer(existing.notes, incoming.notes);
  const notesFrom = useIncomingNotes ? incoming : existing;

  const sources = [...existing.sources];
  for (const s of incoming.sources) {
    const i = sources.findIndex((x) => x.source === s.source && x.sourceId === s.sourceId);
    if (i >= 0) sources[i] = { ...sources[i], ...s };
    else sources.push(s);
  }

  const merged: CatalogFragrance = {
    ...incoming,
    ...stripUndefined(existing),
    perfumers: existing.perfumers.length ? existing.perfumers : incoming.perfumers,
    notes: notesFrom.notes,
    noteIds: notesFrom.noteIds,
    unmappedNotes: [...new Set([...existing.unmappedNotes, ...incoming.unmappedNotes])],
    accords: incoming.accords.length > existing.accords.length ? incoming.accords : existing.accords,
    sources,
    status: existing.status,
    saveCount: existing.saveCount,
  };
  return merged;
}

function stripUndefined<T extends object>(o: T): Partial<T> {
  return Object.fromEntries(Object.entries(o).filter(([, v]) => v !== undefined)) as Partial<T>;
}
