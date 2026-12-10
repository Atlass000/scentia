'use client';

import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { useI18n } from '@/i18n/client';

type Dash = {
  users: { total: number; confirmed: number; locked: number };
  fragrances: { published: number; hidden: number };
  subscriptions: { plan: string; status: string; count: number }[];
  runningInviteGrants: number;
  health: { module: string; databaseReachable: boolean; pendingMigrations: number }[];
  healthy: boolean;
  version: string;
  serverTime: string;
};

export function Dashboard() {
  const { t, locale } = useI18n();
  const [d, setD] = useState<Dash | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    callApi('GET', '/api/v1/admin/dashboard').then((r) => (r.ok ? setD(r.data as Dash) : setFailed(true)));
  }, []);

  if (failed) return <Alert kind="error">{t('account.loadError')}</Alert>;
  if (!d) return <p role="status">{t('account.loading')}</p>;

  return (
    <div className="space-y-8">
      <h1 className="text-3xl font-semibold tracking-tight">{t('admin.nav.dashboard')}</h1>

      <section aria-labelledby="health-h">
        <h2 id="health-h" className="text-xl font-semibold">{t('admin.health')}</h2>
        <p className="mt-2"><Alert kind={d.healthy ? 'success' : 'error'}>{d.healthy ? t('admin.health.ok') : t('admin.health.bad')}</Alert></p>
        <table className="mt-3 w-full text-left text-sm">
          <caption className="sr-only">{t('admin.health')}</caption>
          <thead><tr><th scope="col" className="py-1">{t('admin.health.module')}</th><th scope="col">{t('admin.health.db')}</th><th scope="col">{t('admin.health.migrations')}</th></tr></thead>
          <tbody>
            {d.health.map((m) => (
              <tr key={m.module} className="border-t border-line">
                <th scope="row" className="py-1 font-normal">{m.module}</th>
                <td>{m.databaseReachable ? t('admin.yes') : t('admin.no')}</td>
                <td>{m.pendingMigrations}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <p className="mt-2 text-xs text-muted">{t('admin.version', { version: d.version, time: new Date(d.serverTime).toLocaleString(locale) })}</p>
      </section>

      <section aria-labelledby="num-h">
        <h2 id="num-h" className="text-xl font-semibold">{t('admin.numbers')}</h2>
        <ul className="mt-2 space-y-1 text-sm">
          <li>{t('admin.users.line', { total: d.users.total, confirmed: d.users.confirmed, locked: d.users.locked })}</li>
          <li>{t('admin.fragrances.line', { published: d.fragrances.published, hidden: d.fragrances.hidden })}</li>
          <li>{t('admin.grants.line', { count: d.runningInviteGrants })}</li>
        </ul>
      </section>

      <section aria-labelledby="sub-h">
        <h2 id="sub-h" className="text-xl font-semibold">{t('admin.subscriptions')}</h2>
        {d.subscriptions.length === 0 ? (
          <p className="mt-2 text-sm">{t('admin.none')}</p>
        ) : (
          <ul className="mt-2 space-y-1 text-sm">
            {d.subscriptions.map((s) => <li key={`${s.plan}-${s.status}`}>{s.plan} · {s.status}: {s.count}</li>)}
          </ul>
        )}
      </section>
    </div>
  );
}
