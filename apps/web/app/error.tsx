'use client';

import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { useT } from '@/i18n/client';

export default function ErrorPage({ reset }: { error: Error; reset: () => void }) {
  const t = useT();
  return (
    <Container narrow>
      <h1 className="text-3xl font-semibold tracking-tight">{t('error.title')}</h1>
      <p className="mt-3 text-muted">{t('error.text')}</p>
      <Button onClick={reset} className="mt-6">{t('error.retry')}</Button>
    </Container>
  );
}
