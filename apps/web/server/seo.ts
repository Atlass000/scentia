import type { Metadata } from 'next';
import { locales, type Locale } from '@/i18n/config';

// One place for the head tags every public page shares: canonical, language alternates, Open Graph and Twitter card.
// A page that sets openGraph replaces the layout's, so every page builds its tags here and none is left without them.
const ogLocale: Record<Locale, string> = { en: 'en_US', tr: 'tr_TR' };
const image = { url: '/og.png', width: 1200, height: 630, alt: 'Scentia' };

type Options = {
  /** Language of the page; leave out for the few pages whose language comes from the visitor's cookie. */
  lang?: Locale;
  /** Path without language, for example "/brands/diptyque"; the canonical becomes /{lang}{path}. */
  path: string;
  title: string;
  description?: string;
  /** Pages that must stay out of search results (search answers, personal lists). */
  noindex?: boolean;
  /** Canonical address when it differs from the plain path (for example a numbered page). */
  canonical?: string;
  /** Alternate-language links; default on when a language is given. */
  alternates?: boolean;
  type?: 'website' | 'article';
};

export function pageMetadata(o: Options): Metadata {
  const base = o.lang ? `/${o.lang}${o.path}` : o.path;
  const canonical = o.canonical ?? base;
  const languages = o.lang && o.alternates !== false ? Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}${o.path}`])) : undefined;
  return {
    title: o.title,
    ...(o.description ? { description: o.description } : {}),
    ...(o.noindex ? { robots: { index: false, follow: true } } : {}),
    alternates: { canonical, ...(languages ? { languages } : {}) },
    openGraph: {
      type: o.type ?? 'website',
      title: o.title,
      ...(o.description ? { description: o.description } : {}),
      url: canonical,
      siteName: 'Scentia',
      ...(o.lang ? { locale: ogLocale[o.lang], alternateLocale: Object.keys(locales).filter((l) => l !== o.lang).map((l) => ogLocale[l as Locale]) } : {}),
      images: [image],
    },
    twitter: { card: 'summary_large_image', title: o.title, ...(o.description ? { description: o.description } : {}), images: [image.url] },
  };
}

/** Breadcrumb trail for search engines, built only from names and addresses the page already shows. */
export function breadcrumbJsonLd(site: string, trail: { name: string; path: string }[]): string {
  const data = {
    '@context': 'https://schema.org',
    '@type': 'BreadcrumbList',
    itemListElement: trail.map((item, i) => ({ '@type': 'ListItem', position: i + 1, name: item.name, item: `${site}${item.path}` })),
  };
  // "<" is escaped so the text can never close the script tag.
  return JSON.stringify(data).replace(/</g, '\\u003c');
}
