import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Finder } from '@/components/Finder';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getNotes } from '@/server/catalog';

export const dynamicParams = false;

export function generateStaticParams() {
  return Object.keys(locales).map((lang) => ({ lang }));
}

export async function generateMetadata({ params }: { params: Promise<{ lang: string }> }): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const { t } = await getT();
  return {
    title: `${t('finder.title')} | Scentia`,
    alternates: {
      canonical: `/${lang}/finder`,
      languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/finder`])),
    },
  };
}

export default async function FinderPage({ params }: { params: Promise<{ lang: string }> }) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const { t } = await getT();
  const { families, notes } = await getNotes(lang);
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('finder.title')}</h1>
      <Finder families={families} notes={notes} />
    </Container>
  );
}
