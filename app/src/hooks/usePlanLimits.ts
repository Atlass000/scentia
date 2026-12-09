// src/hooks/usePlanLimits.ts
import { useAuthStore } from '../store';
import { PLAN_LIMITS, PlanName } from '../constants/planLimits';

export interface PlanLimits {
  maxSearchesPerMonth: number;
  maxSearchesPerDay: number;
  maxFavorites: number;
  hasFullCatalog: boolean;
  hasSearchHistory: boolean;
  canSearch: boolean;
  isPremium: boolean;
  searchesLeft: number;
}

function monthKey(d = new Date()) {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;
}

// The server (rateLimit.ts) enforces these limits; this hook only mirrors them for the UI.
export function usePlanLimits(): PlanLimits {
  const { profile } = useAuthStore();
  const plan: PlanName = profile?.subscription && profile.subscription in PLAN_LIMITS ? profile.subscription : 'free';
  const limits = PLAN_LIMITS[plan];

  // Counters from a previous month/day do not count against the current one.
  const monthly = profile?.monthKey === monthKey() ? profile?.monthlySearchCount ?? 0 : 0;
  const today = new Date().toISOString().split('T')[0];
  const daily = profile?.todayKey === today ? profile?.dailySearchCount ?? 0 : 0;
  const searchesLeft = Math.max(0, Math.min(limits.monthly - monthly, limits.daily - daily));

  return {
    maxSearchesPerMonth: limits.monthly,
    maxSearchesPerDay: limits.daily,
    maxFavorites: limits.favorites,
    hasFullCatalog: plan === 'premium',
    hasSearchHistory: plan !== 'free',
    canSearch: searchesLeft > 0,
    isPremium: plan === 'premium',
    searchesLeft,
  };
}
