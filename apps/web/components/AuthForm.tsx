'use client';

import Link from 'next/link';
import { useState, type FormEvent, type ReactNode } from 'react';
import { callApi, problemText, type ApiResult } from '@/client/api';

export type FieldSpec = {
  name: string;
  label: string;
  type?: 'text' | 'email' | 'password';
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
};

export function AuthForm({ title, intro, fields, submitLabel, extra, path, method = 'POST', onSuccess, footer }: Props) {
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<ReactNode>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    const values = Object.fromEntries(new FormData(event.currentTarget).entries());
    const result = await callApi(method, path, { ...values, ...extra });
    setBusy(false);
    if (result.ok) setDone(onSuccess(result));
    else setError(problemText(result));
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center gap-6 p-8">
      <h1 className="text-3xl font-semibold tracking-tight">{title}</h1>
      {done ? (
        <div role="status" className="rounded-md border border-emerald-300 bg-emerald-50 p-4 text-emerald-900">
          {done}
        </div>
      ) : (
        <form onSubmit={submit} className="flex flex-col gap-4">
          {intro && <p className="text-stone-600">{intro}</p>}
          {fields.map((f) => (
            <label key={f.name} className="flex flex-col gap-1 text-sm font-medium">
              {f.label}
              <input
                name={f.name}
                type={f.type ?? 'text'}
                autoComplete={f.autoComplete}
                required
                maxLength={f.type === 'password' ? 128 : 254}
                className="rounded-md border border-stone-300 bg-white px-3 py-2 text-base font-normal"
              />
              {f.hint && <span className="text-xs font-normal text-stone-500">{f.hint}</span>}
            </label>
          ))}
          {error && (
            <p role="alert" className="rounded-md border border-red-300 bg-red-50 p-3 text-sm text-red-800">
              {error}
            </p>
          )}
          <button
            type="submit"
            disabled={busy}
            className="rounded-md bg-stone-900 px-4 py-2 font-medium text-white disabled:opacity-50"
          >
            {busy ? 'Please wait…' : submitLabel}
          </button>
        </form>
      )}
      {footer && <div className="text-sm text-stone-600">{footer}</div>}
      <Link href="/" className="text-sm text-stone-500 underline">
        Back to start
      </Link>
    </main>
  );
}
