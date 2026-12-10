'use client';

import { useEffect, useState, type FormEvent } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Referral = {
  code: string; uses: number; maxUses: number; rewardDays: number; earnedDays: number; inviterCapDays: number;
  redeemed: boolean; rewardPending: boolean; canRedeem: boolean; grantEndsAt: string | null;
};

export const REF_STORAGE_KEY = 'scentia-ref';

export function ReferralCard() {
  const { t, locale } = useI18n();
  const [ref, setRef] = useState<Referral | null>(null);
  const [code, setCode] = useState('');
  const [message, setMessage] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    callApi('GET', '/api/v1/me/referral').then((r) => {
      if (r.ok) setRef(r.data as Referral);
    });
    // A code seen on the register page is kept in this browser until it is used.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setCode(window.localStorage.getItem(REF_STORAGE_KEY) ?? '');
  }, []);

  async function copy() {
    if (!ref) return;
    await navigator.clipboard.writeText(`${window.location.origin}/register?ref=${ref.code}`);
    setCopied(true);
  }

  async function redeem(event: FormEvent) {
    event.preventDefault();
    setMessage(null);
    const r = await callApi('POST', '/api/v1/me/referral/redeem', { code });
    if (r.ok) {
      window.localStorage.removeItem(REF_STORAGE_KEY);
      setRef(r.data as Referral);
      setMessage({ kind: 'success', text: t('referral.redeemed', { days: (r.data as Referral).rewardDays }) });
      return;
    }
    const title = (r.data as { title?: string } | null)?.title ?? '';
    const text =
      r.status === 429 ? t('errors.tooMany')
      : r.status === 404 ? t('referral.notFound')
      : title.includes('own') ? t('referral.own')
      : title.includes('already') ? t('referral.already')
      : title.includes('days old') ? t('referral.tooOld')
      : title.includes('limit') ? t('referral.exhausted')
      : t('errors.generic');
    setMessage({ kind: 'error', text });
  }

  if (!ref) return null;
  return (
    <Container narrow>
      <section aria-labelledby="ref-h" className="mt-8">
        <h2 id="ref-h" className="text-xl font-semibold">{t('referral.title')}</h2>
        <p className="mt-2 text-sm">{t('referral.intro', { days: ref.rewardDays })}</p>
        <p className="mt-3 text-sm">
          {t('referral.yourCode')} <strong data-testid="ref-code" className="font-mono text-base tracking-widest">{ref.code}</strong>
        </p>
        <Button type="button" variant="secondary" onClick={copy} className="mt-2">{copied ? t('referral.copied') : t('referral.copy')}</Button>
        <p className="mt-3 text-sm text-muted">
          {t('referral.stats', { uses: ref.uses, max: ref.maxUses, earned: ref.earnedDays, cap: ref.inviterCapDays })}
        </p>
        {ref.grantEndsAt && <p className="mt-2 text-sm">{t('referral.grant', { date: new Date(ref.grantEndsAt).toLocaleDateString(locale) })}</p>}
        {ref.rewardPending && <p className="mt-2 text-sm">{t('referral.pending')}</p>}

        {message && <div className="mt-3"><Alert kind={message.kind}>{message.text}</Alert></div>}
        {ref.canRedeem && (
          <form onSubmit={redeem} className="mt-4 flex flex-col gap-3">
            <TextField label={t('referral.haveCode')} hint={t('referral.haveCodeHint', { days: ref.rewardDays })} value={code} onChange={(e) => setCode(e.target.value)} autoComplete="off" maxLength={32} required />
            <Button type="submit" className="self-start">{t('referral.redeem')}</Button>
          </form>
        )}
      </section>
    </Container>
  );
}
