import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { fragranceIdPattern } from '@/client/catalog';
import { CatalogList } from '@/components/catalog/CatalogList';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getBrand } from '@/server/catalog';

type Props = { params: Promise<{ lang: string; slug: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> };

const pageOf = (v: string | string[] | undefined) => Math.min(200, Math.max(1, Number.parseInt((Array.isArray(v) ? v[0] : v) ?? '1', 10) || 1));

export async function generateMetadata({ params, searchParams }: Props): Promise<Metadata> {
  const { lang, slug } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(slug)) return {};
  const page = pageOf((await searchParams).page);
  const data = await getBrand(slug, page);
  if (!data) return {};
  const { t } = await getT();
  return {
    title: `${t('brands.metaTitle', { name: data.brand.name })} | Scentia`,
    description: t('brands.metaDescription', { name: data.brand.name, count: data.brand.fragrances }),
    alternates: {
      canonical: page > 1 ? `/${lang}/brands/${slug}?page=${page}` : `/${lang}/brands/${slug}`,
      languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/brands/${slug}`])),
    },
  };
}

export default async function BrandPage({ params, searchParams }: Props) {
  const { lang, slug } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(slug)) notFound();
  const page = pageOf((await searchParams).page);
  const data = await getBrand(slug, page);
  if (!data) notFound();
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{data.brand.name}</h1>
      <CatalogList data={data.fragrances} lang={lang} pageHref={(p) => `/${lang}/brands/${slug}?page=${p}`} />
    </Container>
  );
}
