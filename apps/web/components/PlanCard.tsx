'use client';

import { useSearchParams } from 'next/navigation';
import { Suspense, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button, ButtonLink } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { useI18n } from '@/i18n/client';

type Subscription = { plan: 'free' | 'essential' | 'premium'; status: string; renewsOrEndsAt: string | null; cancelAtPeriodEnd: boolean; canManage: boolean };

function Banner() {
  const { t } = useI18n();
  const checkout = useSearchParams().get('checkout');
  useEffect(() => {
    // Back from the payment page without paying: free the checkout so a new attempt works at once.
    if (checkout === 'cancelled') void callApi('POST', '/api/v1/billing/checkout/leave');
  }, [checkout]);
  if (checkout === 'success') return <Alert kind="success">{t('account.plan.success')}</Alert>;
  if (checkout === 'cancelled') return <Alert kind="info">{t('account.plan.cancelled')}</Alert>;
  return null;
}

export function PlanCard() {
  const { t, locale } = useI18n();
  const [sub, setSub] = useState<Subscription | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me/subscription').then((r) => {
      if (r.ok) setSub(r.data as Subscription);
    });
  }, []);

  async function manage() {
    setError(null);
    const r = await callApi('POST', '/api/v1/billing/portal');
    const url = (r.data as { url?: string } | null)?.url;
    if (r.ok && url) window.location.assign(url);
    else setError(problemText(r, t));
  }

  return (
    <Container narrow>
      <section aria-labelledby="plan-h" className="mt-2">
        <h2 id="plan-h" className="text-xl font-semibold">{t('account.plan.title')}</h2>
        <div className="mt-2 space-y-3">
          <Suspense fallback={null}><Banner /></Suspense>
          {sub && (
            <p className="text-sm">
              {t(`plan.${sub.plan}` as 'plan.free')}
              {sub.plan !== 'free' && sub.renewsOrEndsAt && (
                <>
                  {' · '}
                  {t(sub.cancelAtPeriodEnd ? 'account.plan.ends' : 'account.plan.renews', { date: new Date(sub.renewsOrEndsAt).toLocaleDateString(locale) })}
                </>
              )}
            </p>
          )}
          {error && <Alert kind="error">{error}</Alert>}
          <div className="flex flex-wrap gap-3">
            {sub?.plan === 'free' && <ButtonLink href="/pricing">{t('account.plan.upgrade')}</ButtonLink>}
            {sub?.canManage && <Button type="button" variant="secondary" onClick={manage}>{t('account.plan.manage')}</Button>}
          </div>
        </div>
      </section>
    </Container>
  );
}
