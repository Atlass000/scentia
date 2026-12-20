import { Alert } from '@/components/ui/Alert';
import { Container } from '@/components/ui/Container';
import { getT } from '@/i18n/server';
import type { MessageKey } from '@/i18n/translate';

export type LegalSection = { headingKey: MessageKey; paragraphKeys: MessageKey[] };

/** A legal page: a title, the draft banner, then sections of plain paragraphs under their own headings. */
export async function LegalPage({ titleKey, sections }: { titleKey: MessageKey; sections: LegalSection[] }) {
  const { t } = await getT();
  return (
    <Container>
      <h1 className="display-page">{t(titleKey)}</h1>
      <div className="mt-4">
        <Alert kind="info">{t('legal.draft')}</Alert>
      </div>
      <div className="mt-6 flex flex-col gap-8 text-ink">
        {sections.map((section) => (
          <section key={section.headingKey} aria-labelledby={section.headingKey} className="flex flex-col gap-3">
            <h2 id={section.headingKey} className="text-xl font-medium">{t(section.headingKey)}</h2>
            {section.paragraphKeys.map((key) => (
              <p key={key}>{t(key)}</p>
            ))}
          </section>
        ))}
      </div>
    </Container>
  );
}
