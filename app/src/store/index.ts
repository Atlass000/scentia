// src/store/index.ts
import { create } from 'zustand';
import { persist, createJSONStorage } from 'zustand/middleware';
import { MMKV } from 'react-native-mmkv';
import type { User } from 'firebase/auth';
import type { UserProfile } from '../services/authService';
import type { Fragrance, RankedFragrance, SearchParams } from '../services/fragranceService';

// MMKV storage adapter for Zustand persist
const storage = new MMKV({ id: 'scentia-store' });
const mmkvStorage = {
  getItem: (name: string) => storage.getString(name) ?? null,
  setItem: (name: string, value: string) => storage.set(name, value),
  removeItem: (name: string) => storage.delete(name),
};

// ── AUTH STORE ────────────────────────────────────────────────
interface AuthState {
  user: User | null;
  profile: UserProfile | null;
  isLoading: boolean;
  setUser: (user: User | null) => void;
  setProfile: (profile: UserProfile | null) => void;
  setLoading: (loading: boolean) => void;
  clear: () => void;
}

export const useAuthStore = create<AuthState>()(
  persist(
    (set) => ({
      user: null,
      profile: null,
      isLoading: true,
      setUser: (user) => set({ user }),
      setProfile: (profile) => set({ profile }),
      setLoading: (isLoading) => set({ isLoading }),
      clear: () => set({ user: null, profile: null, isLoading: false }),
    }),
    {
      name: 'auth-store',
      storage: createJSONStorage(() => mmkvStorage),
      partialize: (state) => ({ profile: state.profile }),
    }
  )
);

// ── FINDER STORE ──────────────────────────────────────────────
interface FinderState {
  /** Selected note ids (from services/notes). */
  selectedNotes: string[];
  preference: SearchParams['preference'];
  results: RankedFragrance[];
  isSearching: boolean;
  toggleNote: (noteId: string) => void;
  setPreference: (pref: SearchParams['preference']) => void;
  setResults: (results: RankedFragrance[]) => void;
  setSearching: (searching: boolean) => void;
  reset: () => void;
  getSearchParams: () => SearchParams;
}

export const useFinderStore = create<FinderState>()((set, get) => ({
  selectedNotes: [],
  preference: 'both',
  results: [],
  isSearching: false,
  toggleNote: (noteId) =>
    set((s) => ({
      selectedNotes: s.selectedNotes.includes(noteId)
        ? s.selectedNotes.filter((n) => n !== noteId)
        : [...s.selectedNotes, noteId],
    })),
  setPreference: (preference) => set({ preference }),
  setResults: (results) => set({ results }),
  setSearching: (isSearching) => set({ isSearching }),
  reset: () => set({ selectedNotes: [], preference: 'both', results: [] }),
  getSearchParams: () => ({ noteIds: get().selectedNotes, preference: get().preference }),
}));

// ── FAVORITES STORE ───────────────────────────────────────────
interface FavoritesState {
  favorites: Fragrance[];
  setFavorites: (favs: Fragrance[]) => void;
  addFavorite: (fav: Fragrance) => void;
  removeFavorite: (id: string) => void;
  isFavorite: (id: string) => boolean;
}

export const useFavoritesStore = create<FavoritesState>()(
  persist(
    (set, get) => ({
      favorites: [],
      setFavorites: (favorites) => set({ favorites }),
      addFavorite: (fav) => set((s) => ({ favorites: [fav, ...s.favorites.filter((f) => f.id !== fav.id)] })),
      removeFavorite: (id) =>
        set((s) => ({ favorites: s.favorites.filter((f) => f.id !== id) })),
      isFavorite: (id) => get().favorites.some((f) => f.id === id),
    }),
    {
      name: 'favorites-store',
      storage: createJSONStorage(() => mmkvStorage),
      // v2: favorites are catalog records (phase 2). Older cached shapes are
      // dropped; the list is reloaded from Firestore on the favorites screen.
      version: 2,
      migrate: () => ({ favorites: [] }) as unknown as FavoritesState,
    }
  )
);
