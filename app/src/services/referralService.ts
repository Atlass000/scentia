// src/services/referralService.ts
import { httpsCallable } from 'firebase/functions';
import { functions } from './firebase';

// The referral code is created and stored by the server (getMyReferral): it is random,
// unique, and clients cannot read other people's referral documents.
export async function getReferralStats(): Promise<{ code: string; uses: number; daysEarned: number }> {
  const fn = httpsCallable<void, { code: string; uses: number; daysEarned: number }>(functions, 'getMyReferral');
  const { data } = await fn();
  return data;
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
