'use client';

import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { useT } from '@/i18n/client';

// Limits mirror Billing:* and Library:* in the API settings (ADR-008). No prices are shown here: Stripe shows the real price before paying.
const plans = [
  { code: 'free', limits: 'pricing.free.limits' },
  { code: 'essential', limits: 'pricing.essential.limits', choices: [{ plan: 'essential', interval: 'month', label: 'pricing.choose.month' }] },
  {
    code: 'premium',
    limits: 'pricing.premium.limits',
    choices: [
      { plan: 'premium', interval: 'month', label: 'pricing.choose.month' },
      { plan: 'premium', interval: 'year', label: 'pricing.choose.year' },
    ],
  },
] as const;

export default function PricingPage() {
  const t = useT();
  const router = useRouter();
  const [current, setCurrent] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me/subscription').then((r) => {
      if (r.ok) setCurrent((r.data as { plan: string }).plan);
    });
  }, []);

  async function choose(plan: string, interval: string) {
    setError(null);
    const r = await callApi('POST', '/api/v1/billing/checkout', { plan, interval });
    if (r.status === 401) return router.push('/login');
    const url = (r.data as { url?: string } | null)?.url;
    if (r.ok && url) window.location.assign(url);
    else setError(r.status === 409 ? t('pricing.already') : r.status === 503 ? t('pricing.unavailable') : problemText(r, t));
  }

  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('pricing.title')}</h1>
      <p className="mt-2 text-muted">{t('pricing.intro')}</p>
      {error && <div className="mt-4"><Alert kind="error">{error}</Alert></div>}
      <ul className="mt-6 grid gap-4 sm:grid-cols-3">
        {plans.map((p) => (
          <li key={p.code} className="flex flex-col rounded-control border border-line bg-surface-raised p-4" data-plan={p.code}>
            <h2 className="text-xl font-semibold">{t(`plan.${p.code}` as 'plan.free')}</h2>
            <p className="mt-2 flex-1 text-sm">{t(p.limits)}</p>
            {current === p.code ? (
              <p className="mt-4 text-sm font-medium">{t('pricing.current')}</p>
            ) : (
              'choices' in p && current === 'free' || ('choices' in p && current === null) ? (
                <div className="mt-4 flex flex-col gap-2">
                  {p.choices.map((c) => (
                    <Button key={c.interval} type="button" onClick={() => choose(c.plan, c.interval)}>
                      {t(c.label, { plan: t(`plan.${p.code}` as 'plan.free') })}
                    </Button>
                  ))}
                </div>
              ) : null
            )}
          </li>
        ))}
      </ul>
      <p className="mt-6 text-sm text-muted">{t('pricing.note')}</p>
    </Container>
  );
}
