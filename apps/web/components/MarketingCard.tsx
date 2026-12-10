'use client';

import { useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Container } from '@/components/ui/Container';
import { useI18n } from '@/i18n/client';

export function MarketingCard() {
  const { t } = useI18n();
  const [optIn, setOptIn] = useState<boolean | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me/marketing').then((r) => {
      if (r.ok) setOptIn((r.data as { optIn: boolean }).optIn);
    });
  }, []);

  async function change(next: boolean) {
    setError(null);
    setOptIn(next); // show the choice at once, undo it if the server refuses
    const r = await callApi('PUT', '/api/v1/me/marketing', { optIn: next });
    if (!r.ok) {
      setOptIn(!next);
      setError(problemText(r, t));
    }
  }

  if (optIn === null) return null;
  return (
    <Container narrow>
      <section aria-labelledby="marketing-h" className="mt-2">
        <h2 id="marketing-h" className="text-xl font-semibold">{t('account.marketing.title')}</h2>
        {error && <div className="mt-2"><Alert kind="error">{error}</Alert></div>}
        <label className="mt-2 flex items-start gap-3 text-sm">
          <input type="checkbox" className="mt-1 size-5 shrink-0" checked={optIn} onChange={(e) => change(e.target.checked)} />
          <span>{t('account.marketing.label')}</span>
        </label>
      </section>
    </Container>
  );
}
