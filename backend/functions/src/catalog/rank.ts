// Phase-2 ranking: how well a fragrance's notes overlap the notes a user picked.
// Deliberately simple and explainable; phase 3 replaces it with the full engine.
import { NOTE_FAMILY } from './normalize';
import { CatalogFragrance } from './types';

export interface RankQuery {
  noteIds: string[];
  preference: 'both' | 'niche' | 'designer';
}

export interface RankedFragrance {
  fragrance: CatalogFragrance;
  /** 0..1 — 1 means every picked note is in the fragrance. */
  score: number;
  matchedNoteIds: string[];
}

const EXACT = 3;
const SAME_FAMILY = 1;

export function rankFragrances(candidates: CatalogFragrance[], query: RankQuery): RankedFragrance[] {
  const wanted = [...new Set(query.noteIds)];
  if (!wanted.length) return [];
  const max = wanted.length * EXACT;

  const ranked: RankedFragrance[] = [];
  for (const f of candidates) {
    if (f.status !== 'published') continue;
    if (query.preference !== 'both' && f.category && f.category !== query.preference) continue;

    const have = new Set(f.noteIds);
    const haveFamilies = new Set(f.noteIds.map((id) => NOTE_FAMILY.get(id)).filter(Boolean));
    let points = 0;
    const matched: string[] = [];
    for (const id of wanted) {
      if (have.has(id)) {
        points += EXACT;
        matched.push(id);
      } else if (haveFamilies.has(NOTE_FAMILY.get(id))) {
        points += SAME_FAMILY;
      }
    }
    if (points > 0) ranked.push({ fragrance: f, score: Math.round((points / max) * 1000) / 1000, matchedNoteIds: matched });
  }

  return ranked.sort((a, b) =>
    b.score - a.score ||
    b.fragrance.saveCount - a.fragrance.saveCount ||
    a.fragrance.name.localeCompare(b.fragrance.name));
}
