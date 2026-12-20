import { LegalPage } from '@/components/LegalPage';

export default function TermsPage() {
  return (
    <LegalPage
      titleKey="terms.title"
      sections={[
        { headingKey: 'terms.title', paragraphKeys: ['terms.p1', 'terms.p2'] },
        { headingKey: 'terms.h.community', paragraphKeys: ['terms.m1', 'terms.m2', 'terms.m3'] },
        { headingKey: 'terms.h.info', paragraphKeys: ['terms.i1', 'terms.i2', 'terms.i3', 'terms.i4'] },
        { headingKey: 'terms.h.pilot', paragraphKeys: ['terms.t1'] },
        { headingKey: 'terms.h.plans', paragraphKeys: ['terms.p3'] },
      ]}
    />
  );
}
