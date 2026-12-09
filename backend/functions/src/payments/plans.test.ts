import { loadPriceConfig, planForPrice, isAllowedPrice, planForSubscriptionStatus } from './plans';

const env = {
  STRIPE_ESSENTIAL_PRICE_ID: 'price_ess',
  STRIPE_PREMIUM_MONTHLY_PRICE_ID: 'price_pm',
  STRIPE_PREMIUM_YEARLY_PRICE_ID: 'price_py',
};
const cfg = loadPriceConfig(env);

describe('price allow-list', () => {
  test('known prices are allowed', () => {
    expect(isAllowedPrice('price_ess', cfg)).toBe(true);
    expect(isAllowedPrice('price_pm', cfg)).toBe(true);
    expect(isAllowedPrice('price_py', cfg)).toBe(true);
  });

  test('any other price is rejected (e.g. a $0 price created by an attacker)', () => {
    expect(isAllowedPrice('price_free_hack', cfg)).toBe(false);
    expect(isAllowedPrice('', cfg)).toBe(false);
  });

  test('missing env values never match an empty priceId', () => {
    const empty = loadPriceConfig({});
    expect(isAllowedPrice('', empty)).toBe(false);
    expect(isAllowedPrice('undefined', empty)).toBe(false);
  });
});

describe('planForPrice', () => {
  test('maps each price to its plan', () => {
    expect(planForPrice('price_ess', cfg)).toBe('essential');
    expect(planForPrice('price_pm', cfg)).toBe('premium');
    expect(planForPrice('price_py', cfg)).toBe('premium');
  });

  test('unknown price maps to null, not to premium', () => {
    expect(planForPrice('price_other', cfg)).toBeNull();
  });
});

describe('planForSubscriptionStatus', () => {
  test('active and trialing subscriptions keep their plan', () => {
    expect(planForSubscriptionStatus('active', 'premium')).toBe('premium');
    expect(planForSubscriptionStatus('trialing', 'essential')).toBe('essential');
  });

  test('past_due keeps access during Stripe retries', () => {
    expect(planForSubscriptionStatus('past_due', 'premium')).toBe('premium');
  });

  test('canceled, unpaid and incomplete subscriptions fall back to free', () => {
    for (const s of ['canceled', 'unpaid', 'incomplete', 'incomplete_expired', 'paused']) {
      expect(planForSubscriptionStatus(s, 'premium')).toBe('free');
    }
  });

  test('an unknown price falls back to free', () => {
    expect(planForSubscriptionStatus('active', null)).toBe('free');
  });
});
