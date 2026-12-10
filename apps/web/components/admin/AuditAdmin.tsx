'use client';

import { useCallback, useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { useI18n } from '@/i18n/client';

type Row = { id: string; at: string; adminId: string; action: string; targetType: string; targetId: string; detail: string | null };
type Page = { items: Row[]; page: number; pageSize: number; total: number };

export function AuditAdmin() {
  const { t, locale } = useI18n();
  const [data, setData] = useState<Page | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/audit?page=${p}`);
    if (r.ok) setData(r.data as Page); else setFailed(true);
  }, []);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  return (
    <div>
      <h1 className="text-3xl font-semibold tracking-tight">{t('admin.nav.audit')}</h1>
      <p className="mt-2 text-sm text-muted">{t('admin.audit.intro')}</p>
      {failed && <div className="mt-3"><Alert kind="error">{t('account.loadError')}</Alert></div>}
      {data && (
        <>
          <table className="mt-4 w-full text-left text-sm">
            <caption className="sr-only">{t('admin.nav.audit')}</caption>
            <thead><tr><th scope="col" className="py-1">{t('admin.audit.time')}</th><th scope="col">{t('admin.audit.action')}</th><th scope="col">{t('admin.audit.target')}</th><th scope="col">{t('admin.audit.admin')}</th></tr></thead>
            <tbody>
              {data.items.map((a) => (
                <tr key={a.id} className="border-t border-line align-top">
                  <td className="py-2">{new Date(a.at).toLocaleString(locale)}</td>
                  <td>{a.action}{a.detail && <span className="block break-all text-xs text-muted">{a.detail}</span>}</td>
                  <td className="break-all">{a.targetType}: {a.targetId}</td>
                  <td className="break-all">{a.adminId}</td>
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
