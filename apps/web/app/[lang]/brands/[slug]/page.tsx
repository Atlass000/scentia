import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { fragranceIdPattern } from '@/client/catalog';
import { CatalogList } from '@/components/catalog/CatalogList';
import { Container } from '@/components/ui/Container';
import { isLocale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getBrand } from '@/server/catalog';
import { breadcrumbJsonLd, pageMetadata } from '@/server/seo';

type Props = { params: Promise<{ lang: string; slug: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> };

const pageOf = (v: string | string[] | undefined) => Math.min(200, Math.max(1, Number.parseInt((Array.isArray(v) ? v[0] : v) ?? '1', 10) || 1));

export async function generateMetadata({ params, searchParams }: Props): Promise<Metadata> {
  const { lang, slug } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(slug)) return {};
  const page = pageOf((await searchParams).page);
  const data = await getBrand(slug, page);
  if (!data) return {};
  const { t } = await getT();
  return pageMetadata({
    lang,
    path: `/brands/${slug}`,
    canonical: page > 1 ? `/${lang}/brands/${slug}?page=${page}` : undefined,
    title: `${t('brands.metaTitle', { name: data.brand.name })} | Scentia`,
    description: t('brands.metaDescription', { name: data.brand.name, count: data.brand.fragrances }),
  });
}

export default async function BrandPage({ params, searchParams }: Props) {
  const { lang, slug } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(slug)) notFound();
  const page = pageOf((await searchParams).page);
  const data = await getBrand(slug, page);
  if (!data) notFound();
  const { t } = await getT();
  const site = process.env.SITE_URL ?? 'http://localhost:3000';
  const crumbs = breadcrumbJsonLd(site, [
    { name: 'Scentia', path: '/' },
    { name: t('brands.title'), path: `/${lang}/brands` },
    { name: data.brand.name, path: `/${lang}/brands/${slug}` },
  ]);
  return (
    <Container>
      {/* A data block, not executable script; "<" is escaped so the text can never close the tag. */}
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: crumbs }} />
      <h1 className="display-page">{data.brand.name}</h1>
      <CatalogList data={data.fragrances} lang={lang} pageHref={(p) => `/${lang}/brands/${slug}?page=${p}`} />
    </Container>
  );
}
