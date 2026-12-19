import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';

export async function generateMetadata({ params }: { params: Promise<{ lang: string }> }): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const { t } = await getT();
  return {
    title: `${t('rankings.method.title')} | Scentia`,
    alternates: { canonical: `/${lang}/rankings/method`, languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/rankings/method`])) },
  };
}

export default async function MethodPage({ params }: { params: Promise<{ lang: string }> }) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const { t } = await getT();
  const parts = ['sources', 'weights', 'burst', 'formula', 'confidence', 'lists', 'privacy', 'nightly'] as const;
  return (
    <Container narrow>
      <h1 className="display-page">{t('rankings.method.title')}</h1>
      {parts.map((p) => (
        <section key={p} className="mt-6">
          <h2 className="label-caps text-muted">{t(`rankings.method.${p}.h`)}</h2>
          <p className="mt-2 max-w-prose">{t(`rankings.method.${p}.p`)}</p>
        </section>
      ))}
    </Container>
  );
}
