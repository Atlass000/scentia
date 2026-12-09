// Cloud Functions for the fragrance catalog.
import * as https from 'firebase-functions/v2/https';
import * as scheduler from 'firebase-functions/v2/scheduler';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';
import { z } from 'zod';
import { checkAndIncrementUsage } from '../utils/rateLimit';
import { mergeFragrance, toCatalog } from './merge';
import { NOTE_VOCABULARY } from './normalize';
import { CATALOG, firestoreSearchDeps, fromDoc, getFragrances, saveFragrances, sourceAdapters } from './repository';
import { searchCatalog } from './search';
import { CatalogFragrance, RawFragrance } from './types';

const REGION = 'us-central1';
const KNOWN_NOTES = new Set(NOTE_VOCABULARY.notes.map((n) => n.id));

const SearchSchema = z.object({
  noteIds: z.array(z.string()).min(1).max(20),
  preference: z.enum(['both', 'niche', 'designer']).default('both'),
});

/** Finder search: real catalog fragrances ranked by note overlap. */
export const searchFragrances = https.onCall({ region: REGION, timeoutSeconds: 60, memory: '256MiB' }, async (request) => {
  if (!request.auth) throw new https.HttpsError('unauthenticated', 'Must be signed in');
  const parsed = SearchSchema.safeParse(request.data);
  if (!parsed.success) throw new https.HttpsError('invalid-argument', 'Invalid search');
  const noteIds = [...new Set(parsed.data.noteIds)].filter((id) => KNOWN_NOTES.has(id));
  if (!noteIds.length) throw new https.HttpsError('invalid-argument', 'Pick at least one note');

  try {
    await checkAndIncrementUsage(request.auth.uid);
  } catch (err: unknown) {
    const code = (err as { code?: string }).code;
    if (code === 'MONTHLY_LIMIT') throw new https.HttpsError('resource-exhausted', 'Monthly search limit reached. Upgrade to continue.');
    if (code === 'DAILY_LIMIT') throw new https.HttpsError('resource-exhausted', 'Daily limit reached. Try again tomorrow.');
    throw new https.HttpsError('internal', 'Usage check failed');
  }

  try {
    const { results, enriched } = await searchCatalog(firestoreSearchDeps(), { noteIds, preference: parsed.data.preference });
    logger.info(`searchFragrances uid=${request.auth.uid} notes=${noteIds.join(',')} results=${results.length} enriched=${enriched}`);
    return {
      results: results.map((r) => ({ fragrance: publicFragrance(r.fragrance), score: r.score, matchedNoteIds: r.matchedNoteIds })),
    };
  } catch (err) {
    logger.error('searchFragrances error:', err);
    throw new https.HttpsError('internal', 'Search failed');
  }
});

/** What clients receive: the catalog record without internal bookkeeping. */
function publicFragrance(f: CatalogFragrance) {
  const { unmappedNotes, status, ...rest } = f;
  return rest;
}

const REFRESH_AFTER_DAYS = 30;
const REFRESH_BATCH = 40;

/** Weekly: re-reads records older than 30 days from their own sources (only records we already have). */
export const refreshCatalog = scheduler.onSchedule(
  { schedule: 'every monday 04:00', timeZone: 'Europe/Istanbul', region: REGION, timeoutSeconds: 540 },
  async () => {
    const cutoff = admin.firestore.Timestamp.fromDate(new Date(Date.now() - REFRESH_AFTER_DAYS * 86_400_000));
    const snap = await admin.firestore().collection(CATALOG)
      .where('refreshedAt', '<', cutoff)
      .orderBy('refreshedAt', 'asc')
      .limit(REFRESH_BATCH)
      .get();
    const adapters = new Map(sourceAdapters().map((a) => [a.id, a]));
    const fetchedAt = new Date().toISOString();
    const updated: CatalogFragrance[] = [];

    for (const doc of snap.docs) {
      let record = fromDoc(doc);
      if (!record) continue;
      for (const ref of record.sources) {
        const adapter = adapters.get(ref.source);
        if (!adapter) continue;
        try {
          const raw = await adapter.get(ref.sourceId);
          if (raw) {
            const fresh = toCatalog(raw, fetchedAt);
            if (fresh.id === record.id) record = mergeFragrance(record, fresh);
          }
        } catch (err) {
          logger.warn(`refreshCatalog ${record.id} via ${ref.source} failed: ${(err as Error).message}`);
        }
      }
      updated.push(record);
    }
    if (updated.length) await saveFragrances(updated); // also bumps refreshedAt
    logger.info(`refreshCatalog refreshed=${updated.length}`);
  },
);

async function assertAdmin(uid: string | undefined) {
  if (!uid) throw new https.HttpsError('unauthenticated', 'Must be signed in');
  const snap = await admin.firestore().doc(`admins/${uid}`).get();
  if (!snap.exists || snap.get('role') !== 'admin') throw new https.HttpsError('permission-denied', 'Admins only');
}

const ReviewSchema = z.object({
  submissionId: z.string().min(1).max(128),
  decision: z.enum(['approve', 'reject']),
  note: z.string().max(500).optional(),
});

/** Admin approves or rejects a user's "missing fragrance" suggestion. */
export const reviewSubmission = https.onCall({ region: REGION }, async (request) => {
  await assertAdmin(request.auth?.uid);
  const parsed = ReviewSchema.safeParse(request.data);
  if (!parsed.success) throw new https.HttpsError('invalid-argument', 'Invalid review');
  const { submissionId, decision, note } = parsed.data;

  const ref = admin.firestore().doc(`catalogSubmissions/${submissionId}`);
  const snap = await ref.get();
  if (!snap.exists) throw new https.HttpsError('not-found', 'Submission not found');
  const s = snap.data()!;
  if (s.status !== 'pending') throw new https.HttpsError('failed-precondition', 'Already reviewed');

  let catalogId: string | undefined;
  if (decision === 'approve') {
    const raw: RawFragrance = {
      source: 'submission',
      sourceId: submissionId,
      name: s.name,
      house: s.house,
      notes: { top: s.notes?.top ?? [], heart: s.notes?.heart ?? [], base: s.notes?.base ?? [], untiered: [] },
      ...(s.year ? { year: s.year } : {}),
      ...(s.url ? { url: s.url } : {}),
    };
    const incoming = toCatalog(raw, new Date().toISOString());
    const existing = (await getFragrances([incoming.id])).get(incoming.id) ?? null;
    await saveFragrances([mergeFragrance(existing, incoming)]);
    catalogId = incoming.id;
  }

  await ref.update({
    status: decision === 'approve' ? 'approved' : 'rejected',
    reviewedBy: request.auth!.uid,
    reviewedAt: admin.firestore.FieldValue.serverTimestamp(),
    ...(note ? { reviewNote: note } : {}),
    ...(catalogId ? { catalogId } : {}),
  });
  return { status: decision === 'approve' ? 'approved' : 'rejected', catalogId: catalogId ?? null };
});
