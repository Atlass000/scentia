// src/services/fragranceService.ts
import {
  collection, doc, setDoc, getDoc, getDocs,
  deleteDoc, query, where, orderBy, limit,
  serverTimestamp, Timestamp,
} from 'firebase/firestore';
import { httpsCallable } from 'firebase/functions';
import { db, functions } from './firebase';

export interface SourceRef {
  source: 'scento' | 'perfumepicks' | 'submission' | 'admin';
  sourceId: string;
  url?: string;
  attribution: string;
  license: string;
  fetchedAt: string;
}

export interface NotePyramid { top: string[]; heart: string[]; base: string[]; untiered: string[] }

/** A real fragrance from the Scentia catalog (see docs/DATABASE_SCHEMA.md). */
export interface Fragrance {
  id: string;
  name: string;
  house: string;
  year?: number;
  concentration?: string;
  gender?: 'feminine' | 'masculine' | 'unisex';
  category?: 'niche' | 'designer';
  family?: string;
  perfumers: string[];
  /** Note ids per tier (labels via services/notes). */
  notes: NotePyramid;
  noteIds: string[];
  accords: { name: string; strength?: number }[];
  /** The source's own text, never generated. */
  description?: string;
  sources: SourceRef[];
  saveCount: number;
  /** Favorites saved by the old AI version: not in the catalog, shown as-is. */
  legacy?: boolean;
  legacyNotes?: { top: string; heart: string; base: string };
}

export interface SearchParams {
  noteIds: string[];
  preference: 'both' | 'niche' | 'designer';
}

export interface RankedFragrance {
  fragrance: Fragrance;
  /** 0..1 — share of the picked notes the fragrance contains. */
  score: number;
  matchedNoteIds: string[];
}

export interface SearchHistory {
  id?: string;
  uid: string;
  params: SearchParams;
  results: { id: string; name: string; house: string; score: number }[];
  createdAt: Timestamp;
}

// ── SEARCH ────────────────────────────────────────────────────
export async function searchFragrances(params: SearchParams): Promise<RankedFragrance[]> {
  const fn = httpsCallable<SearchParams, { results: RankedFragrance[] }>(functions, 'searchFragrances');
  const { data } = await fn(params);
  return data.results;
}

// ── CATALOG ───────────────────────────────────────────────────
function catalogFromSnap(id: string, data: Record<string, unknown>): Fragrance {
  const { createdAt, updatedAt, refreshedAt, unmappedNotes, status, ...rest } = data;
  return { ...(rest as unknown as Fragrance), id };
}

export async function getCatalogFragrance(id: string): Promise<Fragrance | null> {
  const snap = await getDoc(doc(db, 'catalog', id));
  return snap.exists() ? catalogFromSnap(snap.id, snap.data()) : null;
}

export async function getPopularFragrances(limitCount = 20): Promise<Fragrance[]> {
  const q = query(
    collection(db, 'catalog'),
    where('status', '==', 'published'),
    orderBy('saveCount', 'desc'),
    limit(limitCount),
  );
  const snap = await getDocs(q);
  return snap.docs.map((d) => catalogFromSnap(d.id, d.data()));
}

// ── FAVORITES ─────────────────────────────────────────────────
// A favorite's document id is the catalog id, so saving twice is harmless.
export async function saveFavorite(uid: string, fragrance: Fragrance): Promise<string> {
  const { legacy, legacyNotes, ...snapshot } = fragrance;
  await setDoc(doc(db, 'users', uid, 'favorites', fragrance.id), {
    ...JSON.parse(JSON.stringify(snapshot)),
    catalogId: fragrance.id,
    savedAt: serverTimestamp(),
  });
  // favoritesCount and the catalog saveCount are maintained server-side (onNewFavorite)
  return fragrance.id;
}

export async function removeFavorite(uid: string, favoriteId: string): Promise<void> {
  await deleteDoc(doc(db, 'users', uid, 'favorites', favoriteId));
  // favoritesCount is maintained server-side (onFavoriteRemoved)
}

/** Old favorites (saved by the AI version) keep their original text and are flagged as legacy. */
function favoriteFromSnap(id: string, d: Record<string, unknown>): Fragrance {
  if (typeof d.catalogId === 'string') {
    const { savedAt, catalogId, ...rest } = d;
    return { ...(rest as unknown as Fragrance), id: catalogId };
  }
  return {
    id,
    name: String(d.name ?? ''),
    house: String(d.house ?? ''),
    perfumers: [],
    notes: { top: [], heart: [], base: [], untiered: [] },
    noteIds: [],
    accords: [],
    sources: [],
    saveCount: 0,
    legacy: true,
    legacyNotes: {
      top: String(d.topNotes ?? ''),
      heart: String(d.heartNotes ?? ''),
      base: String(d.baseNotes ?? ''),
    },
  };
}

export async function getFavorites(uid: string): Promise<Fragrance[]> {
  const q = query(collection(db, 'users', uid, 'favorites'), orderBy('savedAt', 'desc'));
  const snap = await getDocs(q);
  return snap.docs.map((d) => favoriteFromSnap(d.id, d.data()));
}

// ── SEARCH HISTORY ────────────────────────────────────────────
export async function saveSearchHistory(uid: string, params: SearchParams, results: RankedFragrance[]): Promise<void> {
  // searchCount is maintained server-side (rateLimit.ts)
  await setDoc(doc(collection(db, 'users', uid, 'searches')), {
    uid,
    params,
    results: results.slice(0, 10).map((r) => ({ id: r.fragrance.id, name: r.fragrance.name, house: r.fragrance.house, score: r.score })),
    createdAt: serverTimestamp(),
  });
}

export async function getSearchHistory(uid: string, limitCount = 10): Promise<SearchHistory[]> {
  const q = query(collection(db, 'users', uid, 'searches'), orderBy('createdAt', 'desc'), limit(limitCount));
  const snap = await getDocs(q);
  return snap.docs.map((d) => ({ id: d.id, ...d.data() } as SearchHistory));
}

// ── SUGGESTIONS ───────────────────────────────────────────────
export interface FragranceSuggestion {
  name: string;
  house: string;
  year?: number;
  notes?: { top: string[]; heart: string[]; base: string[] };
  url?: string;
  comment?: string;
}

/** "Missing fragrance" suggestion; an admin reviews it before it enters the catalog. */
export async function suggestFragrance(uid: string, s: FragranceSuggestion): Promise<void> {
  await setDoc(doc(collection(db, 'catalogSubmissions')), {
    ...JSON.parse(JSON.stringify(s)),
    uid,
    status: 'pending',
    createdAt: serverTimestamp(),
  });
}
