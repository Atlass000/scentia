'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { callApi } from '@/client/api';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Row = { id: string; email: string; displayName: string; emailConfirmed: boolean; locked: boolean; isAdmin: boolean; createdAt: string };
type Page = { items: Row[]; page: number; pageSize: number; total: number };
type Detail = {
  user: Row;
  plan: { plan: string; status: string; endsAt: string | null };
  referral: { redeemed: boolean; rewardPending: boolean; uses: number; rewardDaysEarned: number; grantEndsAt: string | null };
};

export function UsersAdmin() {
  const id = useSearchParams().get('id');
  return id ? <UserDetail id={id} /> : <UserList />;
}

function UserList() {
  const { t, locale } = useI18n();
  const [query, setQuery] = useState('');
  const [data, setData] = useState<Page | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/users?page=${p}&query=${encodeURIComponent(query)}`);
    if (r.ok) { setData(r.data as Page); setFailed(false); } else setFailed(true);
  }, [query]);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  return (
    <div>
      <h1 className="text-3xl font-semibold tracking-tight">{t('admin.nav.users')}</h1>
      <form role="search" onSubmit={(e: FormEvent) => { e.preventDefault(); void load(1); }} className="mt-4 flex flex-wrap items-end gap-3">
        <TextField label={t('admin.users.search')} value={query} onChange={(e) => setQuery(e.target.value)} maxLength={100} />
        <Button type="submit">{t('admin.searchButton')}</Button>
      </form>
      {failed && <div className="mt-3"><Alert kind="error">{t('account.loadError')}</Alert></div>}
      {data && (
        <>
          <table className="mt-4 w-full text-left text-sm">
            <caption className="sr-only">{t('admin.nav.users')}</caption>
            <thead><tr><th scope="col" className="py-1">{t('admin.users.email')}</th><th scope="col">{t('admin.users.created')}</th><th scope="col">{t('admin.users.state')}</th></tr></thead>
            <tbody>
              {data.items.map((u) => (
                <tr key={u.id} className="border-t border-line">
                  <th scope="row" className="py-2 font-normal"><Link className="underline underline-offset-4" href={`/admin/users?id=${u.id}`}>{u.email}</Link></th>
                  <td>{new Date(u.createdAt).toLocaleDateString(locale)}</td>
                  <td>{[u.isAdmin && t('admin.users.admin'), u.locked && t('admin.users.locked'), !u.emailConfirmed && t('admin.users.unconfirmed')].filter(Boolean).join(', ') || '-'}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {data.items.length === 0 && <p className="mt-3 text-sm">{t('admin.none')}</p>}
          <Pager page={data.page} pageSize={data.pageSize} total={data.total} onPage={(p) => void load(p)} />
        </>
      )}
    </div>
  );
}

function UserDetail({ id }: { id: string }) {
  const { t, locale } = useI18n();
  const [d, setD] = useState<Detail | null>(null);
  const [missing, setMissing] = useState(false);
  const [password, setPassword] = useState('');
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async () => {
    const r = await callApi('GET', `/api/v1/admin/users/${encodeURIComponent(id)}`);
    if (r.ok) setD(r.data as Detail); else setMissing(true);
  }, [id]);

  useEffect(() => {
    // Initial load of the record.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  if (missing) return <Alert kind="error">{t('admin.notFound')}</Alert>;
  if (!d) return <p role="status">{t('account.loading')}</p>;

  async function act(action: 'lock' | 'unlock' | 'sign-out' | 'reset-two-factor') {
    setMsg(null);
    const r = await callApi('POST', `/api/v1/admin/users/${encodeURIComponent(id)}/${action}`, { password });
    setPassword('');
    if (r.ok) { setMsg({ kind: 'success', text: t('admin.done') }); await load(); return; }
    setMsg({ kind: 'error', text: r.status === 403 ? t('admin.wrongPassword') : r.status === 409 ? t('admin.protected') : r.status === 429 ? t('errors.tooMany') : t('errors.generic') });
  }

  const u = d.user;
  return (
    <div>
      <p><Link href="/admin/users" className="text-sm underline underline-offset-4">{t('admin.back')}</Link></p>
      <h1 className="mt-2 text-3xl font-semibold tracking-tight">{u.email}</h1>
      <dl className="mt-3 grid max-w-xl grid-cols-[max-content_1fr] gap-x-6 gap-y-1 text-sm">
        <dt className="text-muted">{t('admin.users.name')}</dt><dd>{u.displayName}</dd>
        <dt className="text-muted">{t('admin.users.created')}</dt><dd>{new Date(u.createdAt).toLocaleString(locale)}</dd>
        <dt className="text-muted">{t('admin.users.state')}</dt>
        <dd>{[u.isAdmin && t('admin.users.admin'), u.locked && t('admin.users.locked'), !u.emailConfirmed && t('admin.users.unconfirmed')].filter(Boolean).join(', ') || t('admin.users.normal')}</dd>
        <dt className="text-muted">{t('admin.users.plan')}</dt><dd>{d.plan.plan} ({d.plan.status})</dd>
        <dt className="text-muted">{t('admin.users.referral')}</dt>
        <dd>{t('admin.users.referralLine', { uses: d.referral.uses, earned: d.referral.rewardDaysEarned, redeemed: d.referral.redeemed ? t('admin.yes') : t('admin.no') })}</dd>
      </dl>

      <section aria-labelledby="act-h" className="mt-6 max-w-xl">
        <h2 id="act-h" className="text-xl font-semibold">{t('admin.users.actions')}</h2>
        {u.isAdmin ? <p className="mt-2 text-sm">{t('admin.protected')}</p> : (
          <>
            <p className="mt-2 text-sm">{t('admin.users.passwordHint')}</p>
            <div className="mt-2"><TextField label={t('admin.users.password')} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} /></div>
            {msg && <div className="mt-3"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
            <div className="mt-3 flex flex-wrap gap-3">
              {u.locked
                ? <Button type="button" variant="secondary" onClick={() => act('unlock')} disabled={!password}>{t('admin.users.unlock')}</Button>
                : <Button type="button" variant="secondary" onClick={() => act('lock')} disabled={!password}>{t('admin.users.lock')}</Button>}
              <Button type="button" variant="secondary" onClick={() => act('sign-out')} disabled={!password}>{t('admin.users.signOut')}</Button>
              <Button type="button" variant="secondary" onClick={() => act('reset-two-factor')} disabled={!password}>{t('admin.users.resetTwoFactor')}</Button>
            </div>
          </>
        )}
      </section>
    </div>
  );
}
