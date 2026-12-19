'use client';

import { useCallback, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

type Row = { kind: string; id: string; fragranceId: string; nickname: string; stars: number | null; text: string; status: string; reportCount: number; createdAt: string };
type Page = { items: Row[]; page: number; pageSize: number; total: number };

const REASONS = ['spam', 'abuse', 'offtopic', 'personal', 'other'] as const;

// Review queue: held reviews (approve or reject) and reported reviews and collections (hide). Removing needs the admin's password.
export function ModerationAdmin() {
  const { t } = useI18n();
  const [view, setView] = useState<'pending' | 'reported' | 'hidden'>('pending');
  const [data, setData] = useState<Page | null>(null);
  const [acting, setActing] = useState<{ id: string; action: 'reject' | 'hide' } | null>(null);
  const [reason, setReason] = useState<(typeof REASONS)[number]>('spam');
  const [password, setPassword] = useState('');
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/moderation?view=${view}&page=${p}`);
    if (r.ok) setData(r.data as Page); else setMsg({ kind: 'error', text: t('account.loadError') });
  }, [view, t]);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  async function decide(id: string, action: string, withPassword: boolean) {
    const r = await callApi('POST', `/api/v1/admin/moderation/${id}/${action}`, withPassword ? { reason, password } : {});
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.moderation.done') });
    setActing(null);
    setPassword('');
    void load(data?.page ?? 1);
  }

  return (
    <div>
      <h1 className="display-page">{t('admin.moderation.title')}</h1>
      <div className="mt-4 flex gap-3" role="group" aria-label={t('admin.moderation.view')}>
        {(['pending', 'reported', 'hidden'] as const).map((v) => (
          <Button key={v} type="button" variant={view === v ? 'primary' : 'secondary'} aria-pressed={view === v} onClick={() => setView(v)}>
            {t(`admin.moderation.view.${v}` as MessageKey)}
          </Button>
        ))}
      </div>
      {msg && <div className="mt-4"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      {data && data.items.length === 0 && <p className="mt-6 text-muted">{t('admin.moderation.empty')}</p>}
      <ul className="mt-6 space-y-4">
        {data?.items.map((row) => (
          <li key={row.id} className="border-t border-line py-4">
            <p className="text-sm text-muted">
              {t(`admin.moderation.kind.${row.kind}` as MessageKey)} · {row.nickname} · {row.fragranceId}
              {row.reportCount > 0 && ` · ${t('admin.moderation.reports', { count: row.reportCount })}`}
            </p>
            <p className="mt-1 max-w-prose whitespace-pre-line">{row.text}</p>
            <div className="mt-2 flex flex-wrap gap-3">
              {view === 'pending' && <Button type="button" onClick={() => decide(row.id, 'approve', false)}>{t('admin.moderation.approve')}</Button>}
              {view === 'pending' && <Button type="button" variant="secondary" onClick={() => setActing({ id: row.id, action: 'reject' })}>{t('admin.moderation.reject')}</Button>}
              {view === 'hidden' && <Button type="button" onClick={() => decide(row.id, 'restore', false)}>{t('admin.moderation.restore')}</Button>}
              {view === 'reported' && <Button type="button" variant="secondary" onClick={() => setActing({ id: row.id, action: 'hide' })}>{t('admin.moderation.hide')}</Button>}
            </div>
            {acting?.id === row.id && (
              <form
                className="mt-3 max-w-sm space-y-3"
                onSubmit={(e) => {
                  e.preventDefault();
                  void decide(row.id, acting.action, true);
                }}
              >
                <label className="flex flex-col gap-1 text-sm">
                  <span className="label-caps text-muted">{t('community.report.reason')}</span>
                  <select value={reason} onChange={(e) => setReason(e.target.value as (typeof REASONS)[number])} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink">
                    {REASONS.map((r) => <option key={r} value={r}>{t(`community.report.reason.${r}` as MessageKey)}</option>)}
                  </select>
                </label>
                <TextField label={t('admin.moderation.password')} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
                <Button type="submit">{t('admin.moderation.confirm')}</Button>
              </form>
            )}
          </li>
        ))}
      </ul>
      {data && <Pager page={data.page} pageSize={data.pageSize} total={data.total} onPage={(p) => void load(p)} />}
    </div>
  );
}
