import type { Metadata } from 'next';
import { LegalPage } from '@/components/LegalPage';
import { getT } from '@/i18n/server';
import { pageMetadata } from '@/server/seo';

export async function generateMetadata(): Promise<Metadata> {
  const { t } = await getT();
  return pageMetadata({ path: '/terms', title: `${t('terms.title')} | Scentia`, description: t('meta.legal.terms') });
}

export default function TermsPage() {
  return <LegalPage titleKey="terms.title" paragraphKeys={['terms.p1', 'terms.p2', 'terms.p3']} />;
}
