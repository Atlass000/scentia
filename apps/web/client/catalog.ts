// Shapes of the catalog API answers (apps/api, Scentia.Catalog.Api). Shared by server and browser code.
export type NoteDto = { id: string | null; name: string };
export type PyramidDto = { top: NoteDto[]; heart: NoteDto[]; base: NoteDto[]; other: NoteDto[] };
export type PhotoDto = { url: string; licence: string; author: string; sourceUrl: string };
export type FragranceDto = {
  id: string;
  name: string;
  house: string;
  year: number | null;
  concentration: string | null;
  gender: 'feminine' | 'masculine' | 'unisex' | null;
  category: 'niche' | 'designer' | null;
  family: string | null;
  description: string | null;
  perfumers: string[];
  notes: PyramidDto;
  accords: { name: string; strength: number | null }[];
  sources: { source: string; url: string | null; attribution: string; license: string }[];
  /** Only present for an approved open-licence photo; the attribution line is shown on the fragrance page. */
  photo?: PhotoDto | null;
};
export type Intensity = 'light' | 'moderate' | 'strong';
export type Season = 'spring' | 'summer' | 'autumn' | 'winter';
/** `intensity` and `seasonsEstimated` are derived by a fixed rule; show them as estimates, never as facts. */
export type SearchResultDto = {
  score: number;
  matchedNoteIds: string[];
  fragrance: FragranceDto;
  intensity: Intensity | null;
  seasonsEstimated: Season[];
};
export type SimilarDto = { score: number; sharedNoteIds: string[]; fragrance: FragranceDto };
export type Quota = { anonymous: boolean; remainingToday: number; remainingThisMonth: number | null };
export type SearchResponse = { results: SearchResultDto[]; enriched: boolean; quota: Quota };
export type NotesResponse = {
  families: { id: string; name: string }[];
  notes: { id: string; family: string; name: string }[];
};

export const maxNotes = 4;
export const maxAvoidNotes = 10;
export const intensities: Intensity[] = ['light', 'moderate', 'strong'];
export const seasons: Season[] = ['spring', 'summer', 'autumn', 'winter'];
export const fragranceIdPattern = /^[a-z0-9-]{1,200}$/;

/** A source link is only ever shown as a link when it is plain https (the API already checks the host). */
export function safeHref(url: string | null): string | null {
  if (!url) return null;
  try {
    const parsed = new URL(url);
    return parsed.protocol === 'https:' ? parsed.href : null;
  } catch {
    return null;
  }
}

/** F8: what the sentence parser understood. `level` says how much of the sentence was used. */
export type AskPartDto = { kind: 'note' | 'family' | 'season' | 'intensity' | 'gender' | 'preference'; value: string; label: string; negated: boolean; key: string };
export type AskSuggestionDto = { id: string; name: string };
export type AskResponse = { understood: AskPartDto[]; unknown: string[]; level: 'none' | 'needs_note' | 'partial' | 'all'; results: SearchResultDto[]; suggestions: AskSuggestionDto[] };
