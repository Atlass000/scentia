'use client';

import { useCallback, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Invite = { id: string; note: string | null; createdAt: string; expiresAt: string; usedAt: string | null };

// Pilot invitations (closed pilot). New codes appear once, right after they are made.
export function InvitationsAdmin() {
  const { t } = useI18n();
  const [rows, setRows] = useState<Invite[]>([]);
  const [now, setNow] = useState(0);
  const [codes, setCodes] = useState<string[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const [form, setForm] = useState({ count: '5', days: '14', note: '' });

  const load = useCallback(async () => {
    const r = await callApi('GET', '/api/v1/admin/invitations');
    if (r.ok) {
      setRows(r.data as Invite[]);
      setNow(Date.now());
    } else setMsg(t('account.loadError'));
  }, [t]);

  useEffect(() => {
    // Initial load of the list.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  async function create(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    const r = await callApi('POST', '/api/v1/admin/invitations', { count: Number(form.count), days: Number(form.days), note: form.note || null });
    if (!r.ok) return setMsg(problemText(r, t));
    setCodes((r.data as { codes: string[] }).codes);
    void load();
  }

  const isExpired = (i: Invite) => !i.usedAt && now > 0 && Date.parse(i.expiresAt) < now;
  const used = rows.filter((i) => i.usedAt).length;
  const expired = rows.filter(isExpired).length;
  return (
    <div>
      <h1 className="display-page">{t('admin.invites.title')}</h1>
      <p className="mt-2 max-w-prose text-sm text-muted">{t('admin.invites.intro')}</p>
      {msg && <div className="mt-4"><Alert kind="error">{msg}</Alert></div>}
      <form className="mt-6 max-w-md space-y-3" onSubmit={create}>
        <TextField label={t('admin.invites.count')} inputMode="numeric" value={form.count} onChange={(e) => setForm({ ...form, count: e.target.value })} required />
        <TextField label={t('admin.invites.days')} inputMode="numeric" value={form.days} onChange={(e) => setForm({ ...form, days: e.target.value })} required />
        <TextField label={t('admin.invites.note')} value={form.note} maxLength={100} onChange={(e) => setForm({ ...form, note: e.target.value })} />
        <Button type="submit">{t('admin.invites.create')}</Button>
      </form>
      {codes.length > 0 && (
        <section className="mt-6" aria-label={t('admin.invites.new')}>
          <h2 className="display-section">{t('admin.invites.new')}</h2>
          <ul className="mt-2 font-mono text-sm" data-testid="new-codes">
            {codes.map((c) => <li key={c} className="py-1">{c}</li>)}
          </ul>
        </section>
      )}
      <h2 className="display-section mt-10">{t('admin.invites.list')}</h2>
      <p className="mt-1 text-sm text-muted">{t('admin.invites.summary', { used, open: rows.length - used - expired, expired })}</p>
      <ul className="mt-3" data-testid="invites-list">
        {rows.map((i) => (
          <li key={i.id} className="border-t border-line py-2 text-sm">
            {i.note ?? '-'} · {i.usedAt ? t('admin.invites.used') : isExpired(i) ? t('admin.invites.expired') : t('admin.invites.open', { date: i.expiresAt.slice(0, 10) })}
          </li>
        ))}
      </ul>
    </div>
  );
}
