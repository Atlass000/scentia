import { LegalPage } from '@/components/LegalPage';

export default function PrivacyPage() {
  return <LegalPage titleKey="privacy.title" paragraphKeys={['privacy.p1', 'privacy.p2', 'privacy.p3', 'privacy.p4', 'privacy.p5']} />;
}
