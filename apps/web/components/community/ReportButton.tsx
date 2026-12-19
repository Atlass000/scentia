'use client';

import { useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useT } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

const REASONS = ['spam', 'abuse', 'offtopic', 'personal', 'other'] as const;

// "Report" for a review or a public collection. Signed-out visitors get a sign-in link instead of a form.
export function ReportButton({ targetType, targetId }: { targetType: 'review' | 'collection'; targetId: string }) {
  const t = useT();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState<(typeof REASONS)[number]>('spam');
  const [note, setNote] = useState('');
  const [state, setState] = useState<{ kind: 'idle' } | { kind: 'done' } | { kind: 'error'; text: string }>({ kind: 'idle' });

  async function submit(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('POST', '/api/v1/reports', { targetType, targetId, reason, note: note.trim() || undefined });
    if (r.status === 401) return setState({ kind: 'error', text: t('community.report.signIn') });
    if (r.ok) return setState({ kind: 'done' });
    setState({ kind: 'error', text: problemText(r, t) });
  }

  if (state.kind === 'done') return <p className="text-sm text-muted" role="status">{t('community.report.thanks')}</p>;
  if (!open) {
    return (
      <button type="button" onClick={() => setOpen(true)} className="inline-flex min-h-11 items-center text-sm text-muted underline underline-offset-4 hover:text-accent">
        {t('community.report')}
      </button>
    );
  }

  return (
    <form onSubmit={submit} className="mt-2 space-y-3 border-t border-line pt-3">
      <label className="flex flex-col gap-1 text-sm">
        <span className="label-caps text-muted">{t('community.report.reason')}</span>
        <select value={reason} onChange={(e) => setReason(e.target.value as (typeof REASONS)[number])} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink">
          {REASONS.map((r) => <option key={r} value={r}>{t(`community.report.reason.${r}` as MessageKey)}</option>)}
        </select>
      </label>
      <label className="flex flex-col gap-1 text-sm">
        <span className="label-caps text-muted">{t('community.report.note')}</span>
        <input value={note} maxLength={200} onChange={(e) => setNote(e.target.value)} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink" />
      </label>
      {state.kind === 'error' && <Alert kind="error">{state.text}</Alert>}
      <div className="flex gap-3">
        <Button type="submit">{t('community.report.send')}</Button>
        <Button type="button" variant="secondary" onClick={() => setOpen(false)}>{t('community.cancel')}</Button>
      </div>
    </form>
  );
}
