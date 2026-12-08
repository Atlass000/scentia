// Firestore access for the catalog. The only place that knows collection names
// and timestamp handling; everything else works with plain CatalogFragrance objects.
import * as admin from 'firebase-admin';
import { createHash } from 'crypto';
import { SOURCE_CACHE_DAYS, SearchDeps } from './search';
import { perfumePicksAdapter } from './sources/perfumePicks';
import { scentoAdapter } from './sources/scento';
import { SourceAdapter } from './sources/types';
import { CatalogFragrance } from './types';

const db = () => admin.firestore();
export const CATALOG = 'catalog';
export const SOURCE_CACHE = 'sourceCache';
const MAX_LOCAL_CANDIDATES = 300;

/** Firestore document → CatalogFragrance (drops server timestamps). */
export function fromDoc(snap: admin.firestore.DocumentSnapshot): CatalogFragrance | null {
  if (!snap.exists) return null;
  const { createdAt, updatedAt, refreshedAt, ...rest } = snap.data() as Record<string, unknown>;
  return { ...(rest as unknown as CatalogFragrance), id: snap.id };
}

function stripUndefined<T extends object>(o: T): T {
  return JSON.parse(JSON.stringify(o)) as T;
}

export async function saveFragrances(records: CatalogFragrance[]): Promise<void> {
  const now = admin.firestore.FieldValue.serverTimestamp();
  for (let i = 0; i < records.length; i += 400) {
    const chunk = records.slice(i, i + 400);
    const refs = chunk.map((r) => db().collection(CATALOG).doc(r.id));
    const snaps = await db().getAll(...refs);
    const batch = db().batch();
    chunk.forEach((r, j) => {
      const { id, ...data } = stripUndefined(r);
      const isNew = !snaps[j].exists;
      batch.set(refs[j], { ...data, updatedAt: now, refreshedAt: now, ...(isNew ? { createdAt: now } : {}) }, { merge: true });
    });
    await batch.commit();
  }
}

export async function getFragrances(ids: string[]): Promise<Map<string, CatalogFragrance>> {
  const out = new Map<string, CatalogFragrance>();
  if (!ids.length) return out;
  const snaps = await db().getAll(...ids.map((id) => db().collection(CATALOG).doc(id)));
  for (const s of snaps) {
    const f = fromDoc(s);
    if (f) out.set(f.id, f);
  }
  return out;
}

export async function findByNoteIds(noteIds: string[]): Promise<CatalogFragrance[]> {
  if (!noteIds.length) return [];
  // array-contains-any accepts up to 30 values; the finder sends far fewer.
  const snap = await db().collection(CATALOG)
    .where('noteIds', 'array-contains-any', noteIds.slice(0, 30))
    .limit(MAX_LOCAL_CANDIDATES)
    .get();
  return snap.docs.map((d) => fromDoc(d)).filter((f): f is CatalogFragrance => !!f);
}

const cacheDocId = (key: string) => createHash('sha256').update(key).digest('hex').slice(0, 40);

export async function cacheGet(key: string, now = new Date()): Promise<string[] | null> {
  const snap = await db().collection(SOURCE_CACHE).doc(cacheDocId(key)).get();
  if (!snap.exists) return null;
  const expiresAt = (snap.get('expiresAt') as admin.firestore.Timestamp | undefined)?.toDate();
  if (!expiresAt || expiresAt < now) return null;
  return (snap.get('ids') as string[]) ?? [];
}

export async function cacheSet(key: string, ids: string[], now = new Date()): Promise<void> {
  const expiresAt = new Date(now.getTime() + SOURCE_CACHE_DAYS * 86_400_000);
  await db().collection(SOURCE_CACHE).doc(cacheDocId(key)).set({
    key,
    ids,
    expiresAt: admin.firestore.Timestamp.fromDate(expiresAt),
  });
}

let adapters: SourceAdapter[] | null = null;
export function sourceAdapters(): SourceAdapter[] {
  adapters ??= [scentoAdapter(), perfumePicksAdapter()];
  return adapters;
}

export function firestoreSearchDeps(): SearchDeps {
  return {
    findByNoteIds,
    getMany: getFragrances,
    save: saveFragrances,
    cacheGet: (k) => cacheGet(k),
    cacheSet: (k, ids) => cacheSet(k, ids),
    adapters: sourceAdapters(),
    now: () => new Date(),
  };
}
