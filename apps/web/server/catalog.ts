import type { BrandItem, CatalogPage } from '@/client/browse';
import type { AskResponse, FragranceDto, NotesResponse, SimilarDto } from '@/client/catalog';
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

/** Catalog search over our own database. Failures give an empty page so the page still renders. */
export async function searchCatalog(params: { q?: string; brand?: string; family?: string; page?: number }): Promise<CatalogPage> {
  const query = new URLSearchParams();
  if (params.q) query.set('q', params.q);
  if (params.brand) query.set('brand', params.brand);
  if (params.family) query.set('family', params.family);
  query.set('page', String(params.page ?? 1));
  try {
    const response = await apiGet(`/api/v1/catalog/search?${query.toString()}`, 300);
    if (!response.ok) return { items: [], page: 1, pageSize: 24, total: 0 };
    return (await response.json()) as CatalogPage;
  } catch {
    return { items: [], page: 1, pageSize: 24, total: 0 };
  }
}

export async function getBrands(): Promise<BrandItem[]> {
  try {
    const response = await apiGet('/api/v1/catalog/brands', 300);
    if (!response.ok) return [];
    const data = (await response.json()) as { brands?: unknown };
    return Array.isArray(data.brands) ? (data.brands as BrandItem[]) : [];
  } catch {
    return [];
  }
}

/** Returns null when the brand does not exist or has no visible fragrance. */
export async function getBrand(slug: string, page: number): Promise<{ brand: BrandItem; fragrances: CatalogPage } | null> {
  const response = await apiGet(`/api/v1/catalog/brands/${encodeURIComponent(slug)}?page=${page}`, 300);
  if (response.status === 404 || response.status === 400) return null;
  if (!response.ok) throw new Error(`Brand request failed (${response.status})`);
  return (await response.json()) as { brand: BrandItem; fragrances: CatalogPage };
}

/** Reviewed fragrances and brands for the sitemap. A failing API must not break the sitemap, so errors give empty lists. */
export async function getSitemapData(): Promise<{ fragrances: { id: string; updatedAt: string }[]; brands: string[] }> {
  try {
    const response = await apiGet('/api/v1/catalog/sitemap', 3600);
    if (!response.ok) return { fragrances: [], brands: [] };
    const data = (await response.json()) as { fragrances?: { id: string; updatedAt: string }[]; brands?: string[] };
    return { fragrances: Array.isArray(data.fragrances) ? data.fragrances : [], brands: Array.isArray(data.brands) ? data.brands : [] };
  } catch {
    return { fragrances: [], brands: [] };
  }
}

export type PublicCollection = { id: string; name: string; description: string; owner: string; items: { id: string; name: string; house: string }[] };

/** Null when the collection is private, hidden or unknown (the API answers all three the same). */
export async function getPublicCollection(id: string): Promise<PublicCollection | null> {
  try {
    const response = await apiGet(`/api/v1/collections/${encodeURIComponent(id)}`, 60);
    if (!response.ok) return null;
    return (await response.json()) as PublicCollection;
  } catch {
    return null;
  }
}

export type OfferDto = {
  sellerId: string; seller: string; url: string; price: number | null; currency: string | null; sizeMl: number | null;
  variant: string | null; freshness: 'fresh' | 'stale' | 'hidden'; checkedAt: string; inStock: boolean | null; sponsored: boolean;
  /** Only present while the API's price-history switch is on, the shop allowed it and the price is shown. */
  history?: { building: boolean; windows: { days: number; min: number; max: number; points: number }[] };
};

/** Offers for the fragrance page. Any failure gives an empty list, so a broken price service never breaks the page. */
export async function getOffers(id: string): Promise<{ offers: OfferDto[]; hasSponsored: boolean; now: number }> {
  try {
    const response = await apiGet(`/api/v1/fragrances/${encodeURIComponent(id)}/offers`, 300);
    if (!response.ok) return { offers: [], hasSponsored: false, now: Date.now() };
    return { ...((await response.json()) as { offers: OfferDto[]; hasSponsored: boolean }), now: Date.now() };
  } catch {
    return { offers: [], hasSponsored: false, now: Date.now() };
  }
}

export type RankingItem = {
  rank: number; fragranceId: string; name: string; house: string; score: number | null;
  confidence: string; raters: number | null; savers: number | null; trend: string | null;
};
export type RankingPage = { kind: string; page: number; pageSize: number; total: number; enoughData: boolean; updatedAt: string | null; items: RankingItem[]; familyOptions: string[]; brandOptions: { slug: string; name: string }[] };

/** Null when the ranking cannot be read; the page then says so instead of showing an empty list as if it were real. */
export async function getRanking(kind: string, page: number, filters: { family?: string; brand?: string } = {}): Promise<RankingPage | null> {
  try {
    const response = await apiGet(`/api/v1/rankings?kind=${encodeURIComponent(kind)}&page=${page}${filters.family ? `&family=${encodeURIComponent(filters.family)}` : ''}${filters.brand ? `&brand=${encodeURIComponent(filters.brand)}` : ''}`, 300);
    if (!response.ok) return null;
    return (await response.json()) as RankingPage;
  } catch {
    return null;
  }
}

/** Natural-language search (F8). Failures give an empty answer so the page still renders. */
export async function askCatalog(text: string, lang: Locale, skip: string[] = []): Promise<AskResponse> {
  const empty: AskResponse = { understood: [], unknown: [], level: 'none', results: [], suggestions: [] };
  try {
    const response = await apiGet(`/api/v1/catalog/ask?q=${encodeURIComponent(text.slice(0, 200))}&lang=${lang}${skip.length ? `&skip=${encodeURIComponent(skip.join(','))}` : ''}`, 300);
    if (!response.ok) return empty;
    const data = (await response.json()) as AskResponse;
    return { ...data, suggestions: data.suggestions ?? [] };
  } catch {
    return empty;
  }
}
