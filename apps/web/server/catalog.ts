import type { FragranceDto, NotesResponse, SimilarDto } from '@/client/catalog';
import type { Locale } from '@/i18n/config';

// Server-side calls to the API (rendering on the server, so it reads API_URL at run time).
const base = () => process.env.API_URL ?? 'http://localhost:8080';

async function apiGet(path: string, revalidate: number): Promise<Response> {
  return fetch(`${base()}${path}`, { next: { revalidate }, signal: AbortSignal.timeout(8000) });
}

export async function getNotes(lang: Locale): Promise<NotesResponse> {
  const response = await apiGet(`/api/v1/notes?lang=${lang}`, 3600);
  if (!response.ok) throw new Error(`Notes request failed (${response.status})`);
  return (await response.json()) as NotesResponse;
}

/** Returns null when the fragrance does not exist (or is not published). Other failures throw. */
export async function getFragrance(id: string, lang: Locale): Promise<FragranceDto | null> {
  const response = await apiGet(`/api/v1/fragrances/${encodeURIComponent(id)}?lang=${lang}`, 300);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error(`Fragrance request failed (${response.status})`);
  return (await response.json()) as FragranceDto;
}

/** Ids for the sitemap. A failing API must not break the sitemap, so errors give an empty list. */
export async function getFragranceIds(): Promise<string[]> {
  try {
    const response = await apiGet('/api/v1/fragrances/ids', 3600);
    if (!response.ok) return [];
    const data = (await response.json()) as { ids?: unknown };
    return Array.isArray(data.ids) ? data.ids.filter((id): id is string => typeof id === 'string') : [];
  } catch {
    return [];
  }
}

/** Fragrances like this one. A failing API must not break the page, so errors give an empty list. */
export async function getSimilar(id: string, lang: Locale): Promise<SimilarDto[]> {
  try {
    const response = await apiGet(`/api/v1/fragrances/${encodeURIComponent(id)}/similar?limit=6&lang=${lang}`, 300);
    if (!response.ok) return [];
    const data = (await response.json()) as { results?: unknown };
    return Array.isArray(data.results) ? (data.results as SimilarDto[]) : [];
  } catch {
    return [];
  }
}
