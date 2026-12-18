import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { CatalogList } from '@/components/catalog/CatalogList';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { searchCatalog } from '@/server/catalog';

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
  const page = Math.min(200, Math.max(1, Number.parseInt(first(sp.page) ?? '1', 10) || 1));
  const { t } = await getT();
  const data = await searchCatalog({ q, page });
  const href = (p: number) => `/${lang}/catalog?${new URLSearchParams({ ...(q ? { q } : {}), page: String(p) }).toString()}`;

  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('catalog.title')}</h1>
      <p className="mt-2 text-muted">{t('catalog.description')}</p>
      <form role="search" action={`/${lang}/catalog`} method="get" className="mt-4 flex flex-wrap items-end gap-3">
        <div className="flex flex-col gap-1">
          <label htmlFor="q" className="text-sm font-medium">{t('catalog.search')}</label>
          <input id="q" name="q" defaultValue={q} maxLength={100} className="min-h-11 w-72 max-w-full rounded-control border border-line-strong bg-surface-raised px-3 text-base" />
        </div>
        <Button type="submit">{t('admin.searchButton')}</Button>
      </form>
      <CatalogList data={data} lang={lang} pageHref={href} />
    </Container>
  );
}
