import { Alert } from '@/components/ui/Alert';
import { Container } from '@/components/ui/Container';
import { getT } from '@/i18n/server';
import type { MessageKey } from '@/i18n/translate';

export async function LegalPage({ titleKey, paragraphKeys }: { titleKey: MessageKey; paragraphKeys: MessageKey[] }) {
  const { t } = await getT();
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t(titleKey)}</h1>
      <div className="mt-4">
        <Alert kind="info">{t('legal.draft')}</Alert>
      </div>
      <div className="mt-6 flex flex-col gap-4 text-ink">
        {paragraphKeys.map((key) => (
          <p key={key}>{t(key)}</p>
        ))}
      </div>
    </Container>
  );
}
