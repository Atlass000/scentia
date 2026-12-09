// Shared admin check for callables. Mirrors the Firestore rules: admins/{uid}.role == 'admin'.
import * as https from 'firebase-functions/v2/https';
import * as admin from 'firebase-admin';

export async function assertAdmin(uid: string | undefined): Promise<void> {
  if (!uid) throw new https.HttpsError('unauthenticated', 'Must be signed in');
  const snap = await admin.firestore().doc(`admins/${uid}`).get();
  if (!snap.exists || snap.get('role') !== 'admin') throw new https.HttpsError('permission-denied', 'Admins only');
}
