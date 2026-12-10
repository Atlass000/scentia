'use client';

import { useEffect, useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Status = { enabled: boolean; recoveryCodesLeft: number };

export function TwoFactorCard() {
  const { t } = useI18n();
  const [status, setStatus] = useState<Status | null>(null);
  const [open, setOpen] = useState(false);
  const [codes, setCodes] = useState<string[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me/two-factor').then((r) => {
      if (r.ok) setStatus(r.data as Status);
    });
  }, []);

  async function regenerate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    const password = String(new FormData(event.currentTarget).get('password') ?? '');
    const r = await callApi('POST', '/api/v1/me/two-factor/recovery-codes', { password });
    if (r.ok) {
      setCodes((r.data as { recoveryCodes: string[] }).recoveryCodes);
      setStatus({ enabled: true, recoveryCodesLeft: (r.data as { recoveryCodes: string[] }).recoveryCodes.length });
      setOpen(false);
    } else setError(problemText(r, t));
  }

  if (!status?.enabled) return null;
  return (
    <Container narrow>
      <section aria-labelledby="tf-h" className="mt-2">
        <h2 id="tf-h" className="text-xl font-semibold">{t('account.twoFactor.title')}</h2>
        <p className="mt-1 text-sm">{t('account.twoFactor.on', { count: status.recoveryCodesLeft })}</p>
        {codes && (
          <div className="mt-3 flex flex-col gap-2">
            <Alert kind="info">{t('account.twoFactor.newCodes')}</Alert>
            <ul className="grid grid-cols-2 gap-2 rounded-control border border-line bg-surface-raised p-4 font-mono text-sm">
              {codes.map((c) => <li key={c}>{c}</li>)}
            </ul>
          </div>
        )}
        {open ? (
          <form onSubmit={regenerate} className="mt-3 flex flex-col gap-3">
            <TextField name="password" type="password" label={t('account.twoFactor.password')} autoComplete="current-password" maxLength={128} required />
            {error && <Alert kind="error">{error}</Alert>}
            <div><Button type="submit">{t('account.twoFactor.confirm')}</Button></div>
          </form>
        ) : (
          <div className="mt-3"><Button type="button" variant="secondary" onClick={() => { setOpen(true); setCodes(null); }}>{t('account.twoFactor.regenerate')}</Button></div>
        )}
      </section>
    </Container>
  );
}
