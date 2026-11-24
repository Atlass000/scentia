// src/services/referralService.ts
import { doc, getDoc, setDoc, serverTimestamp } from 'firebase/firestore';
import { httpsCallable } from 'firebase/functions';
import { db, functions } from './firebase';

export interface ReferralData {
  code: string;
  uid: string;
  uses: number;
  maxUses: number;
  rewardDays: number;
  createdAt: any;
}

// Generate a unique referral code from user's uid
export function generateReferralCode(uid: string): string {
  const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  const seed = uid.slice(-8);
  let code = 'SCT';
  for (let i = 0; i < 5; i++) {
    const charIndex = seed.charCodeAt(i % seed.length) % chars.length;
    code += chars[charIndex];
  }
  return code;
}

// Get or create referral code for user
export async function getOrCreateReferralCode(uid: string): Promise<string> {
  const ref = doc(db, 'referrals', uid);
  const snap = await getDoc(ref);
  if (snap.exists()) return snap.data().code;

  const code = generateReferralCode(uid);
  await setDoc(ref, {
    code,
    uid,
    uses: 0,
    maxUses: 50,
    rewardDays: 30, // 30 days free premium per referral
    createdAt: serverTimestamp(),
  });
  return code;
}

// Apply a referral code during registration.
// Redemption runs on the server (applyReferralCode Cloud Function): the client is
// not allowed to grant Premium or change referral counters.
export async function applyReferralCode(code: string): Promise<{
  success: boolean;
  message: string;
  rewardDays?: number;
}> {
  const fn = httpsCallable<{ code: string }, { success: boolean; message: string; rewardDays?: number }>(
    functions,
    'applyReferralCode',
  );
  const { data } = await fn({ code: code.trim().toUpperCase() });
  return data;
}

// Get referral stats for profile screen
export async function getReferralStats(uid: string): Promise<{ code: string; uses: number; daysEarned: number }> {
  const snap = await getDoc(doc(db, 'referrals', uid));
  if (!snap.exists()) {
    const code = await getOrCreateReferralCode(uid);
    return { code, uses: 0, daysEarned: 0 };
  }
  const data = snap.data();
  return { code: data.code, uses: data.uses, daysEarned: data.uses * data.rewardDays };
}
