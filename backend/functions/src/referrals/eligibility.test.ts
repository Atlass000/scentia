import { checkReferralEligibility, extendPremium, REFERRAL_WINDOW_DAYS } from './eligibility';

const now = new Date('2026-11-25T12:00:00Z');
const daysAgo = (n: number) => new Date(now.getTime() - n * 86_400_000);
const referral = { uid: 'bob', uses: 3, maxUses: 50 };

describe('checkReferralEligibility', () => {
  const base = { redeemerUid: 'alice', redeemerCreatedAt: daysAgo(1), redeemerReferredBy: null, referral, now };

  test('a new account with a valid code is eligible', () => {
    expect(checkReferralEligibility(base)).toEqual({ ok: true });
  });

  test('unknown code', () => {
    expect(checkReferralEligibility({ ...base, referral: null })).toEqual({ ok: false, reason: 'NOT_FOUND' });
  });

  test('cannot use your own code', () => {
    expect(checkReferralEligibility({ ...base, redeemerUid: 'bob' })).toEqual({ ok: false, reason: 'OWN_CODE' });
  });

  test('an account can redeem only one code, ever', () => {
    expect(checkReferralEligibility({ ...base, redeemerReferredBy: 'carol' })).toEqual({ ok: false, reason: 'ALREADY_REFERRED' });
  });

  test(`only accounts younger than ${REFERRAL_WINDOW_DAYS} days`, () => {
    expect(checkReferralEligibility({ ...base, redeemerCreatedAt: daysAgo(REFERRAL_WINDOW_DAYS + 1) }))
      .toEqual({ ok: false, reason: 'ACCOUNT_TOO_OLD' });
  });

  test('missing createdAt is treated as too old (fail closed)', () => {
    expect(checkReferralEligibility({ ...base, redeemerCreatedAt: null })).toEqual({ ok: false, reason: 'ACCOUNT_TOO_OLD' });
  });

  test('a code that reached maxUses is exhausted', () => {
    expect(checkReferralEligibility({ ...base, referral: { ...referral, uses: 50 } })).toEqual({ ok: false, reason: 'EXHAUSTED' });
  });
});

describe('extendPremium', () => {
  test('no current premium: starts from now', () => {
    expect(extendPremium(null, now, 30)).toEqual(new Date('2026-12-25T12:00:00Z'));
  });

  test('expired premium: starts from now, not from the old date', () => {
    expect(extendPremium(daysAgo(10), now, 30)).toEqual(new Date('2026-12-25T12:00:00Z'));
  });

  test('active premium: adds on top of the remaining time', () => {
    const in5 = new Date(now.getTime() + 5 * 86_400_000);
    expect(extendPremium(in5, now, 30)).toEqual(new Date('2026-12-30T12:00:00Z'));
  });
});
