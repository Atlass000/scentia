import type { Metadata } from 'next';
import { LegalPage } from '@/components/LegalPage';
import { getT } from '@/i18n/server';
import { pageMetadata } from '@/server/seo';

export async function generateMetadata(): Promise<Metadata> {
  const { t } = await getT();
  return pageMetadata({ path: '/privacy', title: `${t('privacy.title')} | Scentia`, description: t('meta.legal.privacy') });
}

export default function PrivacyPage() {
  return <LegalPage titleKey="privacy.title" paragraphKeys={['privacy.p1', 'privacy.p2', 'privacy.p3', 'privacy.p4', 'privacy.p5']} />;
}
