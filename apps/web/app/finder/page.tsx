import { Container } from '@/components/ui/Container';
import { getT } from '@/i18n/server';

export default async function FinderPage() {
  const { t } = await getT();
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('finder.title')}</h1>
      <p className="mt-3 text-muted">{t('finder.intro')}</p>
    </Container>
  );
}
