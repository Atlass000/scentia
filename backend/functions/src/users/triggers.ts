// backend/functions/src/users/triggers.ts
import * as functions from 'firebase-functions/v2/firestore';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';

const inc = (n: number) => admin.firestore.FieldValue.increment(n);

// Per-user counters live on users/{uid} and are maintained on the server, never by
// the client (the security rules forbid clients from touching them).
// searchCount is incremented by checkAndIncrementUsage (utils/rateLimit.ts).

// When a new favorite is saved: bump the user's favoritesCount and the catalog saveCount
export const onNewFavorite = functions.onDocumentCreated(
  'users/{uid}/favorites/{favId}',
  async (event) => {
    const db = admin.firestore();
    await db.doc(`users/${event.params.uid}`).update({ favoritesCount: inc(1) }).catch((err) =>
      logger.error('onNewFavorite counter error:', err));

    const data = event.data?.data();
    try {
      if (typeof data?.catalogId === 'string' && data.catalogId) {
        const ref = db.doc(`catalog/${data.catalogId}`);
        if ((await ref.get()).exists) await ref.update({ saveCount: inc(1) });
        return;
      }
      if (!data?.name || !data?.house) return;
      // Legacy favorites (saved before the catalog existed) only have name + house.
      const q = await db.collection('catalog')
        .where('name', '==', data.name)
        .where('house', '==', data.house)
        .limit(1)
        .get();
      if (!q.empty) await q.docs[0].ref.update({ saveCount: inc(1) });
    } catch (err) {
      logger.error('onNewFavorite catalog error:', err);
    }
  }
);

export const onFavoriteRemoved = functions.onDocumentDeleted(
  'users/{uid}/favorites/{favId}',
  async (event) => {
    const userRef = admin.firestore().doc(`users/${event.params.uid}`);
    const snap = await userRef.get();
    // The user doc may already be gone (account deletion) — nothing to update then.
    if (!snap.exists || (snap.data()?.favoritesCount ?? 0) <= 0) return;
    await userRef.update({ favoritesCount: inc(-1) });
  }
);

