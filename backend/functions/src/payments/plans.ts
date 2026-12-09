// Pure Stripe price → plan logic, kept free of Firebase/Stripe so it can be unit-tested.

export type Plan = 'free' | 'essential' | 'premium';

export interface PriceConfig {
  essential: string[];
  premium: string[];
}

/** Reads the allowed Stripe price ids from the environment (backend/.env). */
export function loadPriceConfig(env: Record<string, string | undefined> = process.env): PriceConfig {
  const pick = (...keys: string[]) => keys.map((k) => env[k]).filter((v): v is string => !!v && v.startsWith('price_'));
  return {
    essential: pick('STRIPE_ESSENTIAL_PRICE_ID'),
    premium: pick('STRIPE_PREMIUM_MONTHLY_PRICE_ID', 'STRIPE_PREMIUM_YEARLY_PRICE_ID'),
  };
}

export function planForPrice(priceId: string, cfg: PriceConfig): Exclude<Plan, 'free'> | null {
  if (cfg.essential.includes(priceId)) return 'essential';
  if (cfg.premium.includes(priceId)) return 'premium';
  return null;
}

export function isAllowedPrice(priceId: string, cfg: PriceConfig): boolean {
  return planForPrice(priceId, cfg) !== null;
}

/** Which plan a user has, given a Stripe subscription status and the plan its price maps to. */
export function planForSubscriptionStatus(status: string, pricePlan: Exclude<Plan, 'free'> | null): Plan {
  if (!pricePlan) return 'free';
  return status === 'active' || status === 'trialing' || status === 'past_due' ? pricePlan : 'free';
}
