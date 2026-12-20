'use client';

import { useCallback, useEffect, useRef, useState } from 'react';
import { callApi, callApiForm, problemText } from '@/client/api';
import { safeHref } from '@/client/catalog';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

type Photo = { url: string; licence: string; author: string; sourceUrl: string };
type Row = {
  id: string; name: string; brand: string; year: number | null; source: string; sourceId: string;
  licence: string; author: string; retrievedAt: string; status: string; photo: Photo | null;
};
type Page = { items: Row[]; page: number; pageSize: number; total: number };
type Status = 'pending' | 'approved' | 'rejected';

type ImportResult = { rows: number; added: number; duplicates: number; blocked: number; invalid: number; issues: { line: number; reason: string }[] };
const knownReasons = ['formula', 'licence', 'year', 'columns'];

// Intake queue for records from open sources. Approving or rejecting needs the admin's password; the API is the judge.
export function StagingAdmin() {
  const { t } = useI18n();
  const [view, setView] = useState<Status>('pending');
  const [data, setData] = useState<Page | null>(null);
  const [acting, setActing] = useState<{ id: string; action: 'approve' | 'reject' } | null>(null);
  const [password, setPassword] = useState('');
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/catalog-staging?status=${view}&page=${p}`);
    if (r.ok) setData(r.data as Page); else setMsg({ kind: 'error', text: t('account.loadError') });
  }, [view, t]);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  function choose(v: Status) {
    setView(v);
    setActing(null);
    setPassword('');
    setMsg(null);
  }

  async function decide(id: string, action: 'approve' | 'reject') {
    const r = await callApi('POST', `/api/v1/admin/catalog-staging/${id}/${action}`, { password });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t(action === 'approve' ? 'admin.staging.approved' : 'admin.staging.rejected') });
    setActing(null);
    setPassword('');
    void load(data?.page ?? 1);
  }

  const [label, setLabel] = useState('');
  const [permission, setPermission] = useState(false);
  const [importPassword, setImportPassword] = useState('');
  const [importing, setImporting] = useState(false);
  const [importMsg, setImportMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);
  const [importResult, setImportResult] = useState<ImportResult | null>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  async function importFile() {
    const file = fileRef.current?.files?.[0];
    setImportResult(null);
    if (!file) return setImportMsg({ kind: 'error', text: t('admin.staging.import.needFile') });
    setImporting(true);
    const form = new FormData();
    form.append('label', label);
    form.append('password', importPassword);
    if (permission) form.append('permission', 'true');
    form.append('file', file);
    const r = await callApiForm('/api/v1/admin/catalog-staging/import', form);
    setImporting(false);
    if (!r.ok) return setImportMsg({ kind: 'error', text: problemText(r, t) });
    const result = r.data as ImportResult;
    setImportResult(result);
    setImportMsg({ kind: 'success', text: t('admin.staging.import.done', { rows: result.rows, added: result.added, duplicates: result.duplicates, blocked: result.blocked, invalid: result.invalid }) });
    setImportPassword('');
    if (fileRef.current) fileRef.current.value = '';
    if (view === 'pending') void load(1);
  }

  return (
    <div>
      <h1 className="display-page">{t('admin.staging.title')}</h1>
      <p className="mt-2 max-w-prose text-muted">{t('admin.staging.intro')}</p>
      <section aria-labelledby="staging-import" className="mt-6 max-w-xl border-t border-line pt-4">
        <h2 id="staging-import" className="text-lg font-medium">{t('admin.staging.import.title')}</h2>
        <p className="mt-1 text-sm text-muted">{t('admin.staging.import.intro')}</p>
        <p className="mt-1 text-sm text-muted">{t('admin.staging.import.format')}</p>
        <form
          className="mt-3 space-y-3"
          onSubmit={(e) => {
            e.preventDefault();
            void importFile();
          }}
        >
          <TextField label={t('admin.staging.import.label')} hint={t('admin.staging.import.labelHint')} value={label} onChange={(e) => setLabel(e.target.value)} maxLength={28} pattern="[a-z0-9][a-z0-9\-]{0,27}" autoComplete="off" required />
          <TextField label={t('admin.staging.import.file')} type="file" accept=".csv,text/csv" ref={fileRef} required />
          <label className="flex min-h-11 items-center gap-3 text-sm">
            <input type="checkbox" className="size-5" checked={permission} onChange={(e) => setPermission(e.target.checked)} />
            {t('admin.staging.import.permission')}
          </label>
          <TextField label={t('admin.staging.import.password')} type="password" autoComplete="current-password" value={importPassword} onChange={(e) => setImportPassword(e.target.value)} required />
          <Button type="submit" disabled={importing}>{t(importing ? 'admin.staging.import.busy' : 'admin.staging.import.submit')}</Button>
        </form>
        {importMsg && <div className="mt-3"><Alert kind={importMsg.kind}>{importMsg.text}</Alert></div>}
        {importResult && importResult.issues.length > 0 && (
          <div className="mt-3">
            <h3 className="text-sm font-medium">{t('admin.staging.import.issues')}</h3>
            <ul className="mt-1 list-disc pl-5 text-sm text-muted">
              {importResult.issues.map((i) => (
                <li key={`${i.line}-${i.reason}`}>
                  {t('admin.staging.import.issue', { line: i.line, reason: knownReasons.includes(i.reason) ? t(`admin.staging.import.reason.${i.reason}` as MessageKey) : i.reason })}
                </li>
              ))}
            </ul>
          </div>
        )}
      </section>
      <div className="mt-4 flex flex-wrap gap-3" role="group" aria-label={t('admin.staging.view')}>
        {(['pending', 'approved', 'rejected'] as const).map((v) => (
          <Button key={v} type="button" variant={view === v ? 'primary' : 'secondary'} aria-pressed={view === v} onClick={() => choose(v)}>
            {t(`admin.staging.view.${v}` as MessageKey)}
          </Button>
        ))}
      </div>
      {msg && <div className="mt-4"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      {data && data.items.length === 0 && <p className="mt-6 text-muted">{t('admin.staging.empty')}</p>}
      <ul className="mt-6 space-y-4">
        {data?.items.map((row) => {
          const href = row.photo ? safeHref(row.photo.sourceUrl) : null;
          const photoText = row.photo ? t('admin.staging.photo', { author: row.photo.author, licence: row.photo.licence }) : t('admin.staging.noPhoto');
          return (
            <li key={row.id} className="border-t border-line py-4">
              <p className="font-medium">{row.name}</p>
              <p className="text-sm text-muted">
                {t('admin.staging.meta', { brand: row.brand, year: row.year ?? t('admin.staging.noYear'), source: row.source, licence: row.licence, author: row.author })}
              </p>
              <p className="mt-1 text-sm">
                {href ? <a href={href} rel="noopener noreferrer nofollow" target="_blank" className="underline underline-offset-4">{photoText}</a> : photoText}
              </p>
              {view === 'pending' && (
                <div className="mt-2 flex flex-wrap gap-3">
                  <Button type="button" onClick={() => { setActing({ id: row.id, action: 'approve' }); setPassword(''); setMsg(null); }}>{t('admin.staging.approve')}</Button>
                  <Button type="button" variant="secondary" onClick={() => { setActing({ id: row.id, action: 'reject' }); setPassword(''); setMsg(null); }}>{t('admin.staging.reject')}</Button>
                </div>
              )}
              {acting?.id === row.id && (
                <form
                  className="mt-3 max-w-sm space-y-3"
                  onSubmit={(e) => {
                    e.preventDefault();
                    void decide(row.id, acting.action);
                  }}
                >
                  <TextField label={t('admin.staging.password')} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
                  <Button type="submit">{t(acting.action === 'approve' ? 'admin.staging.confirmApprove' : 'admin.staging.confirmReject')}</Button>
                </form>
              )}
            </li>
          );
        })}
      </ul>
      {data && <Pager page={data.page} pageSize={data.pageSize} total={data.total} onPage={(p) => void load(p)} />}
    </div>
  );
}
