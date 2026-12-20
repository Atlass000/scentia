import type { MetadataRoute } from 'next';
import { locales } from '@/i18n/config';
import { getSitemapData } from '@/server/catalog';

// Rendered per request (the API answer itself is cached for an hour): a build without the API must not freeze an empty sitemap.
export const dynamic = 'force-dynamic';

export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const site = process.env.SITE_URL ?? 'http://localhost:3000';
  const codes = Object.keys(locales);
  const withLanguages = (path: string) => ({
    languages: Object.fromEntries(codes.map((l) => [l, `${site}/${l}${path}`])),
  });
  const entries: MetadataRoute.Sitemap = [{ url: site }, { url: `${site}/pricing` }, { url: `${site}/privacy` }, { url: `${site}/terms` }, { url: `${site}/cookies` }];
  for (const l of codes) {
    entries.push({ url: `${site}/${l}/finder`, alternates: withLanguages('/finder') });
    entries.push({ url: `${site}/${l}/catalog`, alternates: withLanguages('/catalog') });
    entries.push({ url: `${site}/${l}/brands`, alternates: withLanguages('/brands') });
    entries.push({ url: `${site}/${l}/prices`, alternates: withLanguages('/prices') });
    entries.push({ url: `${site}/${l}/rankings`, alternates: withLanguages('/rankings') });
    entries.push({ url: `${site}/${l}/rankings/method`, alternates: withLanguages('/rankings/method') });
  }
  // Only reviewed records are listed: drafts can be searched but search engines are not pointed at them.
  const { fragrances, brands } = await getSitemapData();
  for (const slug of brands) {
    for (const l of codes) {
      entries.push({ url: `${site}/${l}/brands/${slug}`, alternates: withLanguages(`/brands/${slug}`) });
    }
  }
  for (const f of fragrances) {
    for (const l of codes) {
      entries.push({ url: `${site}/${l}/fragrance/${f.id}`, lastModified: f.updatedAt, alternates: withLanguages(`/fragrance/${f.id}`) });
    }
  }
  return entries;
}
