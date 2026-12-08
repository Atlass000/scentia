// backend/functions/src/users/cleanup.ts
import * as functionsV1 from 'firebase-functions/v1';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';

// When an Auth account is deleted, delete every piece of that user's data
// (KVKK / GDPR right to erasure). recursiveDelete removes the user document and
// all subcollections (favorites, searches, ...) regardless of size.
export const onUserDeleted = functionsV1
  .region('us-central1')
  .auth.user()
  .onDelete(async (user) => {
    const uid = user.uid;
    const db = admin.firestore();
    try {
      await db.recursiveDelete(db.doc(`users/${uid}`));
      await db.doc(`referrals/${uid}`).delete();
      // Fragrance suggestions: pending ones are deleted; reviewed ones stay
      // (they may already be in the catalog) but lose the link to the person.
      const subs = await db.collection('catalogSubmissions').where('uid', '==', uid).get();
      const batch = db.batch();
      subs.docs.forEach((d) => {
        if (d.get('status') === 'pending') batch.delete(d.ref);
        else batch.update(d.ref, { uid: admin.firestore.FieldValue.delete(), comment: admin.firestore.FieldValue.delete() });
      });
      if (!subs.empty) await batch.commit();
      logger.info(`Cleaned up data for deleted user: ${uid}`);
    } catch (err) {
      logger.error('onUserDeleted cleanup error:', err);
      throw err; // let the platform retry
    }
  });
