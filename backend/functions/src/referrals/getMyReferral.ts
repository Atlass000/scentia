// backend/functions/src/referrals/getMyReferral.ts
import * as functions from 'firebase-functions/v2/https';
import * as admin from 'firebase-admin';
import { generateReferralCode } from './code';

const MAX_ATTEMPTS = 5;

/**
 * Returns the caller's referral code and stats, creating the code on first use.
 * Created on the server so codes are random and unique and the client never reads
 * other people's referral documents.
 */
export const getMyReferral = functions.onCall({ region: 'us-central1' }, async (request) => {
  if (!request.auth) throw new functions.HttpsError('unauthenticated', 'Must be signed in');
  const uid = request.auth.uid;
  const db = admin.firestore();
  const ref = db.doc(`referrals/${uid}`);

  for (let attempt = 0; attempt < MAX_ATTEMPTS; attempt++) {
    const result = await db.runTransaction(async (tx) => {
      const snap = await tx.get(ref);
      if (snap.exists) return snap.data()!;
      const code = generateReferralCode();
      const clash = await tx.get(db.collection('referrals').where('code', '==', code).limit(1));
      if (!clash.empty) return null; // astronomically unlikely; try another code
      const data = { code, uid, uses: 0, maxUses: 50, rewardDays: 30, createdAt: admin.firestore.FieldValue.serverTimestamp() };
      tx.set(ref, data);
      return { ...data, createdAt: null };
    });
    if (result) {
      return { code: result.code as string, uses: (result.uses ?? 0) as number, daysEarned: (result.uses ?? 0) * (result.rewardDays ?? 0) };
    }
  }
  throw new functions.HttpsError('internal', 'Could not create a referral code');
});
