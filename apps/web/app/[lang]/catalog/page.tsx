import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { CatalogList } from '@/components/catalog/CatalogList';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { AskResults } from '@/components/catalog/AskResults';
import { askCatalog, searchCatalog } from '@/server/catalog';

export const dynamicParams = false;

export function generateStaticParams() {
  return Object.keys(locales).map((lang) => ({ lang }));
}

type Props = { params: Promise<{ lang: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> };

const first = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v);

export async function generateMetadata({ params, searchParams }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const sp = await searchParams;
  const { t } = await getT();
  return {
    title: `${t('catalog.title')} | Scentia`,
    description: t('catalog.description'),
    // Only the bare catalog page is indexed; every search or page of results is not.
    robots: Object.keys(sp).length > 0 ? { index: false, follow: true } : undefined,
    alternates: {
      canonical: `/${lang}/catalog`,
      languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/catalog`])),
    },
  };
}

export default async function CatalogPage({ params, searchParams }: Props) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const sp = await searchParams;
  const q = (first(sp.q) ?? '').slice(0, 100);
  const ask = (first(sp.ask) ?? '').slice(0, 200).trim();
  // Parts the visitor removed from the understood list, e.g. "note:vanilla" or "-note:rose"; anything else is dropped.
  const skip = (first(sp.skip) ?? '').split(',').filter((k) => /^-?[a-z]+:[a-z0-9_-]{1,40}$/.test(k)).slice(0, 10);
  const page = Math.min(200, Math.max(1, Number.parseInt(first(sp.page) ?? '1', 10) || 1));
  const { t } = await getT();
  const data = await searchCatalog({ q, page });
  const asked = ask ? await askCatalog(ask, lang, skip) : null;
  const href = (p: number) => `/${lang}/catalog?${new URLSearchParams({ ...(q ? { q } : {}), page: String(p) }).toString()}`;

  return (
    <Container>
      <h1 className="display-page">{t('catalog.title')}</h1>
      <p className="mt-2 text-muted">{t('catalog.description')}</p>
      <form role="search" aria-label={t('catalog.formName')} action={`/${lang}/catalog`} method="get" className="mt-4 flex flex-wrap items-end gap-3">
        <div className="flex flex-col gap-1">
          <label htmlFor="q" className="text-sm font-medium">{t('catalog.search')}</label>
          <input id="q" name="q" defaultValue={q} maxLength={100} className="min-h-11 w-72 max-w-full rounded-control border border-line-strong bg-surface-raised px-3 text-base" />
        </div>
        <Button type="submit">{t('admin.searchButton')}</Button>
      </form>
      <form role="search" aria-label={t('catalog.formAsk')} action={`/${lang}/catalog`} method="get" className="mt-6 flex flex-wrap items-end gap-3">
        <div className="flex w-full max-w-96 flex-col gap-1">
          <label htmlFor="ask" className="text-sm font-medium">{t('catalog.ask')}</label>
          <input id="ask" name="ask" defaultValue={ask} maxLength={200} aria-describedby="ask-hint" className="min-h-11 w-full rounded-control border border-line-strong bg-surface-raised px-3 text-base" />
        </div>
        <Button type="submit">{t('catalog.askButton')}</Button>
      </form>
      <p id="ask-hint" className="mt-1 text-xs text-muted">{t('catalog.askHint')}</p>
      {asked && <AskResults data={asked} lang={lang} ask={ask} skip={skip} />}
      <CatalogList data={data} lang={lang} pageHref={href} />
    </Container>
  );
}
