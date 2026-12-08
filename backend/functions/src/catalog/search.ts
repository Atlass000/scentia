// Search orchestration: our catalog first, the external sources only when it is
// thin, and only for what the user asked. Dependencies are injected so the logic
// is unit-tested without Firestore or network (search.test.ts).
import * as logger from 'firebase-functions/logger';
import { mergeFragrance, toCatalog } from './merge';
import { NOTE_VOCABULARY } from './normalize';
import { rankFragrances, RankedFragrance, RankQuery } from './rank';
import { SourceAdapter } from './sources/types';
import { CatalogFragrance } from './types';

export const MIN_LOCAL_RESULTS = 6;
export const MAX_RESULTS = 10;
export const MAX_SOURCE_CALLS = 6;
export const PER_CALL_LIMIT = 8;
export const SOURCE_CACHE_DAYS = 7;

export interface SearchDeps {
  findByNoteIds(noteIds: string[]): Promise<CatalogFragrance[]>;
  getMany(ids: string[]): Promise<Map<string, CatalogFragrance>>;
  save(records: CatalogFragrance[]): Promise<void>;
  /** Catalog ids a source returned for the same question recently, or null if not cached/expired. */
  cacheGet(key: string): Promise<string[] | null>;
  cacheSet(key: string, ids: string[]): Promise<void>;
  adapters: SourceAdapter[];
  now(): Date;
}

export interface SearchResult {
  results: RankedFragrance[];
  /** True when external sources were consulted for this search. */
  enriched: boolean;
}

const EN_NAME = new Map(NOTE_VOCABULARY.notes.map((n) => [n.id, n.en]));

/** The note groups we ask sources about: all picked notes (≤4), then the first two alone. */
export function sourceQueries(noteIds: string[]): string[][] {
  const names = noteIds.map((id) => EN_NAME.get(id)).filter((n): n is string => !!n);
  const groups: string[][] = [];
  if (names.length) groups.push(names.slice(0, 4));
  for (const n of names.slice(0, 2)) if (names.length > 1) groups.push([n]);
  return groups;
}

export const cacheKey = (source: string, notes: string[]) =>
  `${source}:notes:${[...notes].map((n) => n.toLowerCase()).sort().join('|')}`;

export async function searchCatalog(deps: SearchDeps, query: RankQuery): Promise<SearchResult> {
  const local = await deps.findByNoteIds(query.noteIds);
  let ranked = rankFragrances(local, query);
  if (ranked.length >= MIN_LOCAL_RESULTS) return { results: ranked.slice(0, MAX_RESULTS), enriched: false };

  const fetchedAt = deps.now().toISOString();
  const incoming = new Map<string, CatalogFragrance>();
  const cachedIds = new Set<string>();
  let calls = 0;

  outer: for (const group of sourceQueries(query.noteIds)) {
    for (const adapter of deps.adapters) {
      const key = cacheKey(adapter.id, group);
      const cached = await deps.cacheGet(key);
      if (cached) {
        cached.forEach((id) => cachedIds.add(id));
        continue;
      }
      if (calls >= MAX_SOURCE_CALLS) break outer;
      calls++;
      try {
        const raws = await adapter.searchByNotes(group, PER_CALL_LIMIT);
        const ids: string[] = [];
        for (const raw of raws) {
          const rec = toCatalog(raw, fetchedAt);
          if (!rec.noteIds.length) continue; // nothing we can match on
          incoming.set(rec.id, mergeFragrance(incoming.get(rec.id) ?? null, rec));
          ids.push(rec.id);
        }
        await deps.cacheSet(key, ids);
      } catch (err) {
        // A source being down must never break search: log and carry on with what we have.
        logger.warn(`source ${adapter.id} failed for [${group.join(', ')}]: ${(err as Error).message}`);
      }
    }
  }

  if (!incoming.size && !cachedIds.size) return { results: ranked.slice(0, MAX_RESULTS), enriched: calls > 0 };

  const existing = await deps.getMany([...new Set([...incoming.keys(), ...cachedIds])]);
  const toSave: CatalogFragrance[] = [];
  for (const [id, rec] of incoming) {
    const merged = mergeFragrance(existing.get(id) ?? null, rec);
    existing.set(id, merged);
    toSave.push(merged);
  }
  if (toSave.length) await deps.save(toSave);

  const byId = new Map(local.map((f) => [f.id, f]));
  for (const [id, f] of existing) byId.set(id, f);
  ranked = rankFragrances([...byId.values()], query);
  return { results: ranked.slice(0, MAX_RESULTS), enriched: calls > 0 };
}
