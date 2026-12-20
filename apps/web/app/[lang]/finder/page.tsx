import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Finder } from '@/components/Finder';
import { Button } from '@/components/ui/Button';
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
      <h1 className="display-page">{t('finder.title')}</h1>
      <form role="search" aria-label={t('finder.askForm')} action={`/${lang}/catalog`} method="get" className="mt-4 flex flex-wrap items-end gap-3">
        <div className="flex w-full max-w-96 flex-col gap-1">
          <label htmlFor="finder-ask" className="text-sm font-medium">{t('finder.askLabel')}</label>
          <input id="finder-ask" name="ask" maxLength={200} aria-describedby="finder-ask-hint" className="min-h-11 w-full rounded-control border border-line-strong bg-surface-raised px-3 text-base" />
        </div>
        <Button type="submit" variant="secondary">{t('finder.askButton')}</Button>
      </form>
      <p id="finder-ask-hint" className="mt-1 text-xs text-muted">{t('finder.askHint')}</p>
      <Finder families={families} notes={notes} />
    </Container>
  );
}
