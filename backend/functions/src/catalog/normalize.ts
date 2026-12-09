// Pure normalization helpers for catalog data. No Firebase imports: unit-tested.
import vocabulary from './notes.json';

export interface NoteDef {
  id: string;
  family: string;
  en: string;
  tr: string;
  aliases: string[];
}

export interface Vocabulary {
  version: number;
  families: { id: string; en: string; tr: string }[];
  notes: NoteDef[];
}

export const NOTE_VOCABULARY = vocabulary as Vocabulary;

/** Lowercase, strip accents/punctuation, fold Turkish i, collapse whitespace. */
export function normalizeText(input: string): string {
  return input
    .replace(/İ/g, 'i')
    .replace(/I/g, 'i')
    .replace(/ı/g, 'i')
    .normalize('NFKD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/&/g, ' and ')
    .replace(/[^a-z0-9]+/g, ' ')
    .trim()
    .replace(/\s+/g, ' ');
}

export function slugify(input: string): string {
  return normalizeText(input).replace(/ /g, '-');
}

// Lookup table: every English name, Turkish name, id and alias → note id.
const NOTE_INDEX: Map<string, string> = (() => {
  const index = new Map<string, string>();
  for (const n of NOTE_VOCABULARY.notes) {
    for (const key of [n.id.replace(/-/g, ' '), n.en, n.tr, ...n.aliases]) {
      index.set(normalizeText(key), n.id);
    }
  }
  return index;
})();

export const NOTE_FAMILY: Map<string, string> = new Map(NOTE_VOCABULARY.notes.map((n) => [n.id, n.family]));

/** Maps a note name from any source to our note id, or null if we don't know it. */
export function noteIdFor(name: string): string | null {
  // "Agarwood (Oud)": try the whole name, the part before the brackets, then the part inside.
  const forms = [name, name.replace(/\(.*?\)/g, ''), ...[...name.matchAll(/\(([^)]*)\)/g)].map((m) => m[1])];
  for (const form of forms) {
    const key = normalizeText(form);
    if (!key) continue;
    const candidates = [key, key.replace(/ (notes?|accords?|absolute|essence|oil)$/, ''), key.replace(/s$/, '')];
    for (const c of candidates) {
      const id = NOTE_INDEX.get(c);
      if (id) return id;
    }
  }
  return null;
}

/** Maps many names; known ids are de-duplicated in order, unknown names are returned as given. */
export function noteIdsFor(names: string[]): { ids: string[]; unknown: string[] } {
  const ids: string[] = [];
  const unknown: string[] = [];
  for (const name of names) {
    const id = noteIdFor(name);
    if (id) {
      if (!ids.includes(id)) ids.push(id);
    } else if (name.trim()) {
      unknown.push(name.trim());
    }
  }
  return { ids, unknown };
}

// Common abbreviations / alternative spellings of houses.
const HOUSE_ALIASES: Record<string, string> = {
  'mfk': 'Maison Francis Kurkdjian',
  'maison francis kurkdjian paris': 'Maison Francis Kurkdjian',
  'ysl': 'Yves Saint Laurent',
  'saint laurent': 'Yves Saint Laurent',
  'christian dior': 'Dior',
  'parfums de marly': 'Parfums de Marly',
  'pdm': 'Parfums de Marly',
  'jo malone': 'Jo Malone London',
  'creed boutique': 'Creed',
  'armani': 'Giorgio Armani',
  'ch': 'Carolina Herrera',
  'tf': 'Tom Ford',
};

export function canonicalHouse(house: string): string {
  const trimmed = house.trim().replace(/\s+/g, ' ');
  return HOUSE_ALIASES[normalizeText(trimmed)] ?? trimmed;
}

/** Removes a redundant leading house name ("Tom Ford Oud Wood" → "Oud Wood"). */
export function cleanName(name: string, house: string): string {
  const trimmed = name.trim().replace(/\s+/g, ' ');
  const prefix = house.trim() + ' ';
  if (trimmed.toLowerCase().startsWith(prefix.toLowerCase())) {
    const rest = trimmed.slice(prefix.length).trim();
    // Keep names where the house word is part of the product name ("Dior Homme").
    if (rest.split(' ').length >= 2) return rest;
  }
  return trimmed;
}

/** Stable document id for a fragrance: `<house-slug>--<name-slug>`. */
export function catalogIdFor(house: string, name: string): string {
  const h = canonicalHouse(house);
  return `${slugify(h)}--${slugify(cleanName(name, h))}`;
}
