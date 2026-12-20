import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Container } from '@/components/ui/Container';
import { isLocale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { pageMetadata } from '@/server/seo';

export async function generateMetadata({ params }: { params: Promise<{ lang: string }> }): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const { t } = await getT();
  return pageMetadata({ lang, path: '/prices', title: `${t('prices.title')} | Scentia`, description: t('meta.prices') });
}

export default async function PricesPage({ params }: { params: Promise<{ lang: string }> }) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const { t } = await getT();
  const parts = ['sell', 'sources', 'fresh', 'order', 'money', 'fake'] as const;
  return (
    <Container narrow>
      <h1 className="display-page">{t('prices.title')}</h1>
      {parts.map((p) => (
        <section key={p} className="mt-6">
          <h2 className="label-caps text-muted">{t(`prices.${p}.h`)}</h2>
          <p className="mt-2 max-w-prose">{t(`prices.${p}.p`)}</p>
        </section>
      ))}
    </Container>
  );
}
