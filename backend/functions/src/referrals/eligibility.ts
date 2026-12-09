// Pure referral rules, kept free of Firebase so they can be unit-tested.

/** A referral code can only be redeemed by an account younger than this. */
export const REFERRAL_WINDOW_DAYS = 7;
const DAY_MS = 86_400_000;

export type ReferralRejection = 'NOT_FOUND' | 'OWN_CODE' | 'ALREADY_REFERRED' | 'ACCOUNT_TOO_OLD' | 'EXHAUSTED';
export type ReferralCheck = { ok: true } | { ok: false; reason: ReferralRejection };

export interface ReferralCheckInput {
  redeemerUid: string;
  redeemerCreatedAt: Date | null;
  redeemerReferredBy: string | null | undefined;
  referral: { uid: string; uses: number; maxUses: number } | null;
  now: Date;
}

export function checkReferralEligibility(input: ReferralCheckInput): ReferralCheck {
  const { redeemerUid, redeemerCreatedAt, redeemerReferredBy, referral, now } = input;
  if (!referral) return { ok: false, reason: 'NOT_FOUND' };
  if (referral.uid === redeemerUid) return { ok: false, reason: 'OWN_CODE' };
  if (redeemerReferredBy) return { ok: false, reason: 'ALREADY_REFERRED' };
  if (!redeemerCreatedAt || now.getTime() - redeemerCreatedAt.getTime() > REFERRAL_WINDOW_DAYS * DAY_MS) {
    return { ok: false, reason: 'ACCOUNT_TOO_OLD' };
  }
  if (referral.uses >= referral.maxUses) return { ok: false, reason: 'EXHAUSTED' };
  return { ok: true };
}

/** New Premium expiry: `days` added to whichever is later, now or the current expiry. */
export function extendPremium(currentExpiry: Date | null, now: Date, days: number): Date {
  const start = currentExpiry && currentExpiry.getTime() > now.getTime() ? currentExpiry : now;
  return new Date(start.getTime() + days * DAY_MS);
}
