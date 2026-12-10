'use client';

import QRCode from 'qrcode';
import { useRouter } from 'next/navigation';
import { useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { TextField } from '@/components/ui/TextField';
import { useT } from '@/i18n/client';

type Setup = { sharedKey: string; otpAuthUri: string };

// Mandatory first-time set-up: scan the code, prove it works, then keep the recovery codes.
export default function TwoFactorSetupPage() {
  const t = useT();
  const router = useRouter();
  const [setup, setSetup] = useState<Setup | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [recovery, setRecovery] = useState<string[] | null>(null);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Starting is a button, not an effect: every start makes a new secret, and a double-run would replace it.
  async function start() {
    setBusy(true);
    setError(null);
    const r = await callApi('POST', '/api/v1/auth/two-factor/setup');
    setBusy(false);
    if (r.status === 401) return router.replace('/login');
    if (!r.ok) return setError(problemText(r, t));
    const data = r.data as Setup;
    setSetup(data);
    setQr(await QRCode.toDataURL(data.otpAuthUri, { margin: 1, width: 192 }));
  }

  async function enable(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    const code = String(new FormData(event.currentTarget).get('code') ?? '');
    const r = await callApi('POST', '/api/v1/auth/two-factor/enable', { code });
    setBusy(false);
    if (r.ok) setRecovery((r.data as { recoveryCodes: string[] }).recoveryCodes);
    else setError(problemText(r, t));
  }

  if (recovery) {
    return (
      <Container narrow>
        <div className="flex flex-col gap-4">
          <h1 className="text-3xl font-semibold tracking-tight">{t('twoFactor.recovery.title')}</h1>
          <Alert kind="info">{t('twoFactor.recovery.warning')}</Alert>
          <ul className="grid grid-cols-2 gap-2 rounded-control border border-line bg-surface-raised p-4 font-mono text-sm" data-testid="recovery-codes">
            {recovery.map((c) => <li key={c}>{c}</li>)}
          </ul>
          <div className="flex flex-wrap gap-3">
            <Button type="button" variant="secondary" onClick={() => navigator.clipboard.writeText(recovery.join('\n'))}>{t('twoFactor.recovery.copy')}</Button>
          </div>
          <label className="flex items-start gap-3 text-sm">
            <input type="checkbox" className="mt-1 size-5 shrink-0" checked={saved} onChange={(e) => setSaved(e.target.checked)} />
            <span>{t('twoFactor.recovery.saved')}</span>
          </label>
          <div>
            <Button type="button" disabled={!saved} onClick={() => router.push('/account')}>{t('twoFactor.recovery.continue')}</Button>
          </div>
        </div>
      </Container>
    );
  }

  return (
    <Container narrow>
      <div className="flex flex-col gap-6">
        <h1 className="text-3xl font-semibold tracking-tight">{t('twoFactor.setup.title')}</h1>
        <p className="text-muted">{t('twoFactor.setup.intro')}</p>
        {error && <Alert kind="error">{error}</Alert>}
        {!setup ? (
          <div><Button type="button" disabled={busy} onClick={start}>{t('twoFactor.setup.start')}</Button></div>
        ) : (
          <form onSubmit={enable} className="flex flex-col gap-4">
            <ol className="list-decimal ps-5 text-sm">
              <li>{t('twoFactor.setup.step1')}</li>
              <li>{t('twoFactor.setup.step2')}</li>
              <li>{t('twoFactor.setup.step3')}</li>
            </ol>
            {qr && (
              // eslint-disable-next-line @next/next/no-img-element
              <img src={qr} alt={t('twoFactor.setup.qrAlt')} width={192} height={192} className="rounded-control border border-line bg-white" />
            )}
            <p className="text-sm">{t('twoFactor.setup.manual')} <code className="break-all font-mono" data-testid="shared-key">{setup.sharedKey}</code></p>
            <TextField name="code" label={t('twoFactor.code')} autoComplete="one-time-code" inputMode="numeric" maxLength={12} required />
            <Button type="submit" disabled={busy}>{busy ? t('form.wait') : t('twoFactor.setup.submit')}</Button>
          </form>
        )}
      </div>
    </Container>
  );
}
