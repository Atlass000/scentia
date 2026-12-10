import { LegalPage } from '@/components/LegalPage';

export default function TermsPage() {
  return <LegalPage titleKey="terms.title" paragraphKeys={['terms.p1', 'terms.p2', 'terms.p3']} />;
}
