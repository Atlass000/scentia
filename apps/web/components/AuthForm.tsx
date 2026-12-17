'use client';

import Link from 'next/link';
import { useCallback, useState, type FormEvent, type ReactNode } from 'react';
import { callApi, problemText, type ApiResult } from '@/client/api';
import { useT } from '@/i18n/client';
import { Alert } from './ui/Alert';
import { Button } from './ui/Button';
import { HumanCheck } from './HumanCheck';
import { useSiteKey } from './HumanCheckContext';
import { Container } from './ui/Container';
import { TextField } from './ui/TextField';

export type FieldSpec = {
  name: string;
  label: ReactNode;
  type?: 'text' | 'email' | 'password' | 'date' | 'checkbox';
  // Checkboxes are required unless marked optional (e.g. marketing consent).
  optional?: boolean;
  autoComplete?: string;
  hint?: string;
};

type Props = {
  title: string;
  intro?: ReactNode;
  fields: FieldSpec[];
  submitLabel: string;
  // Extra values sent with the form (e.g. ids taken from an e-mail link).
  extra?: Record<string, unknown>;
  path: string;
  method?: 'POST' | 'DELETE';
  onSuccess: (result: ApiResult) => ReactNode;
  footer?: ReactNode;
  // Pages that hold several forms use h2 so there is a single h1.
  headingLevel?: 1 | 2;
  showBackLink?: boolean;
  // Adds the bot check (Cloudflare Turnstile) and sends its token as humanToken.
  humanCheck?: boolean;
};

export function AuthForm({
  title,
  intro,
  fields,
  submitLabel,
  extra,
  path,
  method = 'POST',
  onSuccess,
  footer,
  headingLevel = 1,
  showBackLink = true,
  humanCheck = false,
}: Props) {
  const t = useT();
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<ReactNode>(null);
  const [busy, setBusy] = useState(false);
  const [humanToken, setHumanToken] = useState<string | null>(null);
  const siteKey = useSiteKey();
  const needsToken = humanCheck && siteKey !== null;
  const onToken = useCallback((token: string | null) => setHumanToken(token), []);
  const Heading = headingLevel === 1 ? 'h1' : 'h2';

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    const form = event.currentTarget;
    const values: Record<string, unknown> = Object.fromEntries(new FormData(form).entries());
    // Checkboxes go to the API as real booleans (an unticked box is absent from FormData).
    for (const f of fields) {
      if (f.type === 'checkbox') values[f.name] = (form.elements.namedItem(f.name) as HTMLInputElement).checked;
    }
    const result = await callApi(method, path, { ...values, ...extra, ...(needsToken ? { humanToken } : {}) });
    setBusy(false);
    if (result.ok) setDone(onSuccess(result));
    else setError(problemText(result, t));
  }

  return (
    <Container narrow>
      <div className="flex flex-col gap-6">
        <Heading className="text-3xl font-semibold tracking-tight">{title}</Heading>
        {done ? (
          <Alert kind="success">{done}</Alert>
        ) : (
          <form onSubmit={submit} className="flex flex-col gap-4">
            {intro && <p className="text-muted">{intro}</p>}
            {fields.map((f) =>
              f.type === 'checkbox' ? (
                <label key={f.name} className="flex items-start gap-3 text-sm text-ink">
                  <input type="checkbox" name={f.name} required={!f.optional} className="mt-1 size-5 shrink-0" />
                  <span>{f.label}</span>
                </label>
              ) : (
              <TextField
                key={f.name}
                name={f.name}
                label={f.label as string}
                type={f.type ?? 'text'}
                autoComplete={f.autoComplete}
                hint={f.hint}
                required
                max={f.type === 'date' ? new Date().toISOString().slice(0, 10) : undefined}
                maxLength={f.type === 'password' ? 128 : 254}
              />
              ),
            )}
            {humanCheck && <HumanCheck onToken={onToken} />}
            {error && <Alert kind="error">{error}</Alert>}
            <Button type="submit" disabled={busy || (needsToken && !humanToken)}>
              {busy ? t('form.wait') : submitLabel}
            </Button>
          </form>
        )}
        {footer && <div className="text-sm text-muted">{footer}</div>}
        {showBackLink && (
          <Link href="/" className="text-sm text-muted underline underline-offset-4">
            {t('form.back')}
          </Link>
        )}
      </div>
    </Container>
  );
}
