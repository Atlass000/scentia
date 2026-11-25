// src/services/notes.ts — the note vocabulary (same file as the server's
// backend/functions/src/catalog/notes.json; a backend test keeps them identical).
import vocabulary from '../constants/notes.json';
import { currentLocale } from '../i18n';

export interface NoteDef { id: string; family: string; en: string; tr: string; aliases: string[] }
export interface FamilyDef { id: string; en: string; tr: string }

const VOCAB = vocabulary as { version: number; families: FamilyDef[]; notes: NoteDef[] };
const BY_ID = new Map(VOCAB.notes.map((n) => [n.id, n]));

const FAMILY_ICON: Record<string, string> = {
  floral: '🌸', woody: '🪵', citrus: '🍋', oriental: '✨', fresh: '🌊', gourmand: '🍯', fougere: '🌿', chypre: '🍃',
};

const pick = (o: { en: string; tr: string }) => (currentLocale === 'tr' ? o.tr : o.en);

/** Note families with their notes, in vocabulary order — drives the finder. */
export const NOTE_FAMILIES = VOCAB.families.map((f) => ({
  id: f.id,
  label: pick(f),
  icon: FAMILY_ICON[f.id] ?? '•',
  notes: VOCAB.notes.filter((n) => n.family === f.id).map((n) => ({ id: n.id, label: pick(n) })),
}));

/** Display name of a note id in the user's language (unknown ids are shown as given). */
export function noteLabel(id: string): string {
  const n = BY_ID.get(id);
  return n ? pick(n) : id;
}

export function noteLabels(ids: string[]): string {
  return ids.map(noteLabel).join(', ');
}
