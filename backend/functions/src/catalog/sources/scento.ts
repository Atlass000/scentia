// Scento Perfume API — free, no key. https://www.scento.com/developers/perfume-api
// Terms (2026-11-25): building tools that read from it is allowed; overloading it
// and copying it wholesale to rebuild a competing catalogue are not. We therefore
// only query it on demand for what a user searches, cache answers, and link back.
import { RawFragrance } from '../types';
import { extractAll, extractFragrance, ExtractedFragrance } from './extract';
import { HttpOptions, requestJson } from './http';
import { SourceAdapter } from './types';

export const SCENTO_BASE = 'https://www.scento.com/api/perfume/v1';
/** /materials/match accepts 1–4 materials and returns perfumes containing all of them. */
export const SCENTO_MAX_MATERIALS = 4;

type Folio = { detail?: unknown; scento_page?: { url?: string }; continuation?: string | null };

function slugFromUrl(url?: string): string | undefined {
  if (!url) return undefined;
  const last = url.replace(/[?#].*$/, '').replace(/\/+$/, '').split('/').pop();
  return last || undefined;
}

function toRaw(e: ExtractedFragrance, fallbackUrl?: string): RawFragrance | null {
  const url = e.url ?? fallbackUrl;
  const sourceId = e.sourceId ?? slugFromUrl(url);
  if (!sourceId) return null;
  const raw: RawFragrance = { source: 'scento', sourceId, name: e.name, house: e.house, notes: e.notes };
  if (url) raw.url = url;
  for (const k of ['year', 'concentration', 'gender', 'family', 'perfumers', 'accords', 'description'] as const) {
    if (e[k] !== undefined) (raw as unknown as Record<string, unknown>)[k] = e[k];
  }
  return raw;
}

const hasPyramid = (r: RawFragrance) =>
  r.notes.top.length + r.notes.heart.length + r.notes.base.length + r.notes.untiered.length > 0;

export function scentoAdapter(opts: HttpOptions = {}): SourceAdapter {
  const http = { minIntervalMs: 1000, ...opts }; // at most ~1 request/second: never overload the service

  async function getFolio(path: string, params: Record<string, string> = {}): Promise<Folio> {
    const qs = new URLSearchParams({ lang: 'en', ...params }).toString();
    const { body } = await requestJson(`${SCENTO_BASE}${path}?${qs}`, {}, http);
    return (body ?? {}) as Folio;
  }

  async function get(sourceId: string): Promise<RawFragrance | null> {
    try {
      const folio = await getFolio(`/perfumes/${encodeURIComponent(sourceId)}`);
      const detail = folio.detail;
      const direct = detail && typeof detail === 'object' && !Array.isArray(detail)
        ? extractFragrance(detail as Record<string, unknown>)
        : null;
      const e = direct ?? extractAll(detail)[0];
      if (!e) return null;
      return toRaw({ ...e, sourceId: e.sourceId ?? sourceId }, folio.scento_page?.url);
    } catch (err) {
      if ((err as { status?: number }).status === 404) return null;
      throw err;
    }
  }

  /** List results often omit the pyramid: fill it from the portrait for the first `limit`. */
  async function complete(list: RawFragrance[], limit: number): Promise<RawFragrance[]> {
    const out: RawFragrance[] = [];
    for (const r of list.slice(0, limit)) {
      out.push(hasPyramid(r) ? r : (await get(r.sourceId)) ?? r);
    }
    return out;
  }

  return {
    id: 'scento',

    async searchByNotes(notes, limit) {
      const materials = notes.slice(0, SCENTO_MAX_MATERIALS);
      if (!materials.length) return [];
      const folio = await getFolio('/materials/match', { materials: materials.join(',') });
      const list = extractAll(folio.detail).map((e) => toRaw(e)).filter((r): r is RawFragrance => !!r);
      return complete(list, limit);
    },

    async searchByName(query, limit) {
      if (!query.trim()) return [];
      const folio = await getFolio('/perfumes', { q: query.trim() });
      const list = extractAll(folio.detail).map((e) => toRaw(e)).filter((r): r is RawFragrance => !!r);
      return complete(list, limit);
    },

    get,
  };
}
