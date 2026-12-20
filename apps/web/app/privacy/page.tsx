import { LegalPage } from '@/components/LegalPage';

export default function PrivacyPage() {
  return (
    <LegalPage
      titleKey="privacy.title"
      sections={[
        { headingKey: 'privacy.h.account', paragraphKeys: ['privacy.p1', 'privacy.p2'] },
        { headingKey: 'privacy.h.community', paragraphKeys: ['privacy.c1', 'privacy.c2', 'privacy.c3'] },
        { headingKey: 'privacy.h.rankings', paragraphKeys: ['privacy.r1'] },
        { headingKey: 'privacy.h.prices', paragraphKeys: ['privacy.s1'] },
        { headingKey: 'privacy.h.search', paragraphKeys: ['privacy.q1', 'privacy.q2'] },
        { headingKey: 'privacy.h.pilot', paragraphKeys: ['privacy.t1', 'privacy.t2'] },
        { headingKey: 'privacy.h.others', paragraphKeys: ['privacy.p5', 'privacy.o1', 'privacy.o2'] },
        { headingKey: 'privacy.h.keep', paragraphKeys: ['privacy.k1'] },
        { headingKey: 'privacy.h.rights', paragraphKeys: ['privacy.w1', 'privacy.p3', 'privacy.p4'] },
      ]}
    />
  );
}
