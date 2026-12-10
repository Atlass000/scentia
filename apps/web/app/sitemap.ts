import type { MetadataRoute } from 'next';
import { locales } from '@/i18n/config';
import { getFragranceIds } from '@/server/catalog';

// Rendered per request (the API answer itself is cached for an hour): a build without the API must not freeze an empty sitemap.
export const dynamic = 'force-dynamic';

export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const site = process.env.SITE_URL ?? 'http://localhost:3000';
  const codes = Object.keys(locales);
  const withLanguages = (path: string) => ({
    languages: Object.fromEntries(codes.map((l) => [l, `${site}/${l}${path}`])),
  });
  const entries: MetadataRoute.Sitemap = [{ url: site }];
  for (const l of codes) {
    entries.push({ url: `${site}/${l}/finder`, alternates: withLanguages('/finder') });
  }
  for (const id of await getFragranceIds()) {
    for (const l of codes) {
      entries.push({ url: `${site}/${l}/fragrance/${id}`, alternates: withLanguages(`/fragrance/${id}`) });
    }
  }
  return entries;
}
