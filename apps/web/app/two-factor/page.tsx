'use client';

import { useRouter } from 'next/navigation';
import { useEffect, useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { TextField } from '@/components/ui/TextField';
import { useT } from '@/i18n/client';

// Second step of sign-in: the password was right, now an authenticator code (or a recovery code) is needed.
export default function TwoFactorPage() {
  const t = useT();
  const router = useRouter();
  const [useRecovery, setUseRecovery] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    callApi('GET', '/api/v1/auth/two-factor').then((r) => {
      if (!r.ok) router.replace('/login');
      else if ((r.data as { state: string }).state === 'setup') router.replace('/two-factor/setup');
    });
  }, [router]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    const value = String(new FormData(event.currentTarget).get('code') ?? '');
    const r = await callApi('POST', '/api/v1/auth/two-factor/verify', useRecovery ? { recoveryCode: value } : { code: value });
    setBusy(false);
    if (r.ok) router.push('/account');
    else setError(r.status === 401 && !/code/i.test(JSON.stringify(r.data)) ? t('twoFactor.expired') : problemText(r, t));
  }

  return (
    <Container narrow>
      <div className="flex flex-col gap-6">
        <h1 className="text-3xl font-semibold tracking-tight">{t('twoFactor.verify.title')}</h1>
        <form onSubmit={submit} className="flex flex-col gap-4">
          <p className="text-muted">{useRecovery ? t('twoFactor.verify.recoveryIntro') : t('twoFactor.verify.intro')}</p>
          <TextField
            key={useRecovery ? 'recovery' : 'code'}
            name="code"
            label={useRecovery ? t('twoFactor.recoveryCode') : t('twoFactor.code')}
            autoComplete="one-time-code"
            inputMode={useRecovery ? 'text' : 'numeric'}
            maxLength={64}
            required
            autoFocus
          />
          {error && <Alert kind="error">{error}</Alert>}
          <Button type="submit" disabled={busy}>{busy ? t('form.wait') : t('twoFactor.verify.submit')}</Button>
          <button type="button" className="text-start text-sm underline" onClick={() => { setUseRecovery(!useRecovery); setError(null); }}>
            {useRecovery ? t('twoFactor.useApp') : t('twoFactor.useRecovery')}
          </button>
        </form>
      </div>
    </Container>
  );
}
