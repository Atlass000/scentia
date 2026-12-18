import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getBrands } from '@/server/catalog';

export const dynamicParams = false;

export function generateStaticParams() {
  return Object.keys(locales).map((lang) => ({ lang }));
}

export async function generateMetadata({ params }: { params: Promise<{ lang: string }> }): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const { t } = await getT();
  return {
    title: `${t('brands.title')} | Scentia`,
    alternates: { canonical: `/${lang}/brands`, languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/brands`])) },
  };
}

export default async function BrandsPage({ params }: { params: Promise<{ lang: string }> }) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const { t } = await getT();
  const brands = await getBrands();
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('brands.title')}</h1>
      {brands.length === 0 ? <p className="mt-4 text-sm">{t('catalog.none')}</p> : (
        <ul className="mt-4 grid gap-2 sm:grid-cols-2">
          {brands.map((b) => (
            <li key={b.slug}>
              <Link href={`/${lang}/brands/${b.slug}`} className="inline-flex min-h-8 items-center underline-offset-4 hover:underline">{b.name}</Link>
              <span className="text-sm text-muted"> ({b.fragrances})</span>
            </li>
          ))}
        </ul>
      )}
    </Container>
  );
}
