import type { Metadata } from 'next';
import { LegalPage } from '@/components/LegalPage';
import { getT } from '@/i18n/server';
import { pageMetadata } from '@/server/seo';

export async function generateMetadata(): Promise<Metadata> {
  const { t } = await getT();
  return pageMetadata({ path: '/cookies', title: `${t('cookies.title')} | Scentia`, description: t('meta.legal.cookies') });
}

export default function CookiesPage() {
  return (
    <LegalPage
      titleKey="cookies.title"
      sections={[
        { headingKey: 'cookies.h.cookies', paragraphKeys: ['cookies.p1'] },
        { headingKey: 'cookies.h.storage', paragraphKeys: ['cookies.s1'] },
        { headingKey: 'cookies.h.others', paragraphKeys: ['cookies.o1'] },
        { headingKey: 'cookies.h.choice', paragraphKeys: ['cookies.p2'] },
      ]}
    />
  );
}
