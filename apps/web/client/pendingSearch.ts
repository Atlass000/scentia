// A visitor who runs out of free searches keeps their finder selection until they come back signed in.
// Stays on this device only (note ids and filter values, no personal data), at most 24 hours, removed once restored.
// Storage can be missing or throw (private mode, blocked storage): every call fails quietly.

const KEY = 'scentia-pending-search';
const MAX_AGE_MS = 24 * 60 * 60 * 1000;

export type PendingSearch = {
  notes: string[];
  avoid: string[];
  intensity: string;
  season: string;
  preference: string;
};

type Stored = PendingSearch & { v: 1; savedAt: number };

export function savePendingSearch(search: PendingSearch): void {
  try {
    const value: Stored = { v: 1, savedAt: Date.now(), ...search };
    window.localStorage.setItem(KEY, JSON.stringify(value));
  } catch {
    // not available: nothing to restore later
  }
}

export function clearPendingSearch(): void {
  try {
    window.localStorage.removeItem(KEY);
  } catch {
    // not available
  }
}

const strings = (value: unknown): string[] =>
  Array.isArray(value) ? value.filter((x): x is string => typeof x === 'string').slice(0, 20) : [];

// Reads and removes the saved selection. Returns null when there is none, it is too old or it is not ours.
export function takePendingSearch(): PendingSearch | null {
  let raw: string | null = null;
  try {
    raw = window.localStorage.getItem(KEY);
  } catch {
    return null;
  }
  if (raw === null) return null;
  clearPendingSearch();
  try {
    const data = JSON.parse(raw) as Partial<Stored> | null;
    if (!data || data.v !== 1 || typeof data.savedAt !== 'number' || Date.now() - data.savedAt > MAX_AGE_MS) return null;
    return {
      notes: strings(data.notes),
      avoid: strings(data.avoid),
      intensity: typeof data.intensity === 'string' ? data.intensity : '',
      season: typeof data.season === 'string' ? data.season : '',
      preference: typeof data.preference === 'string' ? data.preference : 'both',
    };
  } catch {
    return null;
  }
}
