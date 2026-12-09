// Search limits per plan. MUST match LIMITS in backend/functions/src/utils/rateLimit.ts,
// which is the one that is actually enforced; this copy only drives the UI.
export const PLAN_LIMITS = {
  free:      { daily: 3,   monthly: 15,       favorites: 5 },
  essential: { daily: 10,  monthly: 100,      favorites: Infinity },
  premium:   { daily: 100, monthly: Infinity, favorites: Infinity },
} as const;

export type PlanName = keyof typeof PLAN_LIMITS;
