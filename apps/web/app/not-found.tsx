import { ButtonLink } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { getT } from '@/i18n/server';

export default async function NotFound() {
  const { t } = await getT();
  return (
    <Container narrow>
      <h1 className="text-3xl font-semibold tracking-tight">{t('notFound.title')}</h1>
      <p className="mt-3 text-muted">{t('notFound.text')}</p>
      <ButtonLink href="/" className="mt-6">{t('notFound.home')}</ButtonLink>
    </Container>
  );
}
