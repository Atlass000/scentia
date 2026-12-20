import { LegalPage } from '@/components/LegalPage';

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
