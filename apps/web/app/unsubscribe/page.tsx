'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense, useState } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { useT } from '@/i18n/client';

function Unsubscribe() {
  const t = useT();
  const token = useSearchParams().get('token') ?? '';
  const [state, setState] = useState<'idle' | 'busy' | 'done' | 'failed'>('idle');

  async function confirm() {
    setState('busy');
    const r = await callApi('POST', '/api/v1/marketing/unsubscribe', { token });
    setState(r.ok ? 'done' : 'failed');
  }

  return (
    <Container narrow>
      <div className="flex flex-col gap-4">
        <h1 className="text-3xl font-semibold tracking-tight">{t('unsubscribe.title')}</h1>
        {state === 'done' ? (
          <Alert kind="success">{t('unsubscribe.done')}</Alert>
        ) : (
          <>
            <p className="text-muted">{t('unsubscribe.intro')}</p>
            {state === 'failed' && <Alert kind="error">{t('unsubscribe.failed')}</Alert>}
            <div>
              <Button type="button" disabled={state === 'busy' || !token} onClick={confirm}>{t('unsubscribe.submit')}</Button>
            </div>
          </>
        )}
        <Link href="/" className="text-sm text-muted underline underline-offset-4">{t('form.back')}</Link>
      </div>
    </Container>
  );
}

export default function UnsubscribePage() {
  return <Suspense fallback={null}><Unsubscribe /></Suspense>;
}
