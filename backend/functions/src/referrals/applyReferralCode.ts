// backend/functions/src/referrals/applyReferralCode.ts
import * as functions from 'firebase-functions/v2/https';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';
import { z } from 'zod';
import { checkReferralEligibility, extendPremium, ReferralRejection } from './eligibility';

const InputSchema = z.object({ code: z.string().trim().min(4).max(16) });

const MESSAGES: Record<ReferralRejection, string> = {
  NOT_FOUND: 'Invalid referral code.',
  OWN_CODE: 'You cannot use your own referral code.',
  ALREADY_REFERRED: 'You have already used a referral code.',
  ACCOUNT_TOO_OLD: 'Referral codes can only be used in your first week.',
  EXHAUSTED: 'This referral code has reached its limit.',
};

/**
 * Redeems a referral code for the calling user. Everything happens in one
 * transaction so a code cannot be used twice in parallel and both rewards are
 * granted together or not at all.
 */
export const applyReferralCode = functions.onCall({ region: 'us-central1' }, async (request) => {
  if (!request.auth) throw new functions.HttpsError('unauthenticated', 'Must be signed in');
  const parsed = InputSchema.safeParse(request.data);
  if (!parsed.success) throw new functions.HttpsError('invalid-argument', 'Invalid referral code.');

  const uid = request.auth.uid;
  const code = parsed.data.code.toUpperCase();
  const db = admin.firestore();

  const result = await db.runTransaction(async (tx) => {
    const codeSnap = await tx.get(db.collection('referrals').where('code', '==', code).limit(1));
    const referralDoc = codeSnap.docs[0];
    const referral = referralDoc?.data();

    const redeemerRef = db.doc(`users/${uid}`);
    const redeemerSnap = await tx.get(redeemerRef);
    if (!redeemerSnap.exists) throw new functions.HttpsError('failed-precondition', 'Profile not found');
    const redeemer = redeemerSnap.data()!;

    const now = new Date();
    const check = checkReferralEligibility({
      redeemerUid: uid,
      redeemerCreatedAt: redeemer.createdAt?.toDate?.() ?? null,
      redeemerReferredBy: redeemer.referredBy,
      referral: referral ? { uid: referral.uid, uses: referral.uses ?? 0, maxUses: referral.maxUses ?? 0 } : null,
      now,
    });
    if (!check.ok) return check;

    const rewardDays: number = referral!.rewardDays;
    const referrerRef = db.doc(`users/${referral!.uid}`);
    const referrerSnap = await tx.get(referrerRef);

    tx.update(redeemerRef, {
      subscription: 'premium',
      subscriptionExpiresAt: admin.firestore.Timestamp.fromDate(
        extendPremium(redeemer.subscriptionExpiresAt?.toDate?.() ?? null, now, rewardDays)),
      referredBy: referral!.uid,
      referralCode: code,
    });
    if (referrerSnap.exists) {
      const referrer = referrerSnap.data()!;
      tx.update(referrerRef, {
        subscription: referrer.subscription === 'free' || !referrer.subscription ? 'premium' : referrer.subscription,
        subscriptionExpiresAt: admin.firestore.Timestamp.fromDate(
          extendPremium(referrer.subscriptionExpiresAt?.toDate?.() ?? null, now, rewardDays)),
      });
    }
    tx.update(referralDoc!.ref, { uses: admin.firestore.FieldValue.increment(1) });
    return { ok: true as const, rewardDays };
  });

  if (!result.ok) {
    logger.info(`applyReferralCode rejected uid=${uid} reason=${result.reason}`);
    return { success: false, message: MESSAGES[result.reason] };
  }
  logger.info(`applyReferralCode ok uid=${uid}`);
  return { success: true, message: `You get ${result.rewardDays} days Premium free!`, rewardDays: result.rewardDays };
});
