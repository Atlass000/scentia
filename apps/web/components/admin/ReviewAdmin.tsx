'use client';

import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { callApi } from '@/client/api';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Row = { id: string; name: string; brand: string; status: string; updatedAt: string };
type Page = { items: Row[]; page: number; pageSize: number; total: number };
type Quality = { v1Records: number; v2Records: number; missingInV2: number; withoutSource: string[]; duplicateCandidates: string[][]; recordsWithUnmappedNotes: number; staleCacheEntries: number };

const STATUSES = ['draft', 'in_review', 'published', 'hidden'] as const;
const STATUS_KEY = {
  draft: 'admin.review.status.draft', in_review: 'admin.review.status.in_review',
  published: 'admin.review.status.published', hidden: 'admin.review.status.hidden',
} as const;
const MOVE_KEY = {
  draft: 'admin.review.to.draft', in_review: 'admin.review.to.in_review',
  published: 'admin.review.to.published', hidden: 'admin.review.to.hidden',
} as const;
type Status = (typeof STATUSES)[number];
// Mirrors the API's allowed moves; the API is the judge, this only decides which buttons to show.
const NEXT: Record<string, Status[]> = { draft: ['in_review', 'hidden'], in_review: ['published', 'draft'], published: ['hidden'], hidden: ['draft'] };

export function ReviewAdmin() {
  const { t } = useI18n();
  const [status, setStatus] = useState<string>('draft');
  const [data, setData] = useState<Page | null>(null);
  const [quality, setQuality] = useState<Quality | null>(null);
  const [mergeFrom, setMergeFrom] = useState('');
  const [mergeInto, setMergeInto] = useState('');
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/review?status=${status}&page=${p}`);
    if (r.ok) setData(r.data as Page); else setMsg({ kind: 'error', text: t('account.loadError') });
  }, [status, t]);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  async function move(id: string, target: string) {
    const r = await callApi('POST', `/api/v1/admin/review/${encodeURIComponent(id)}/status`, { status: target });
    setMsg(r.ok ? { kind: 'success', text: t('admin.review.moved') } : { kind: 'error', text: t('admin.review.notAllowed') });
    if (r.ok) void load(data?.page ?? 1);
  }

  async function merge(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('POST', `/api/v1/admin/review/${encodeURIComponent(mergeFrom.trim())}/merge`, { intoId: mergeInto.trim() });
    setMsg(r.ok ? { kind: 'success', text: t('admin.review.merged') } : { kind: 'error', text: t('admin.review.notAllowed') });
    if (r.ok) { setMergeFrom(''); setMergeInto(''); void load(1); }
  }

  async function showQuality() {
    const r = await callApi('GET', '/api/v1/admin/catalog/quality');
    if (r.ok) setQuality(r.data as Quality); else setMsg({ kind: 'error', text: t('account.loadError') });
  }

  return (
    <div>
      <h1 className="text-3xl font-semibold tracking-tight">{t('admin.nav.review')}</h1>
      {msg && <div className="mt-3" role="status"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      <div className="mt-4 flex flex-col gap-1">
        <label htmlFor="review-status" className="text-sm font-medium">{t('admin.catalog.status')}</label>
        <select id="review-status" value={status} onChange={(e) => setStatus(e.target.value)} className="min-h-11 w-48 rounded-control border border-line-strong bg-surface-raised px-3 text-base">
          {STATUSES.map((s) => <option key={s} value={s}>{t(STATUS_KEY[s])}</option>)}
        </select>
      </div>
      {data && (
        <>
          <table className="mt-4 w-full text-left text-sm">
            <caption className="sr-only">{t('admin.nav.review')}</caption>
            <thead><tr><th scope="col" className="py-1">{t('admin.catalog.name')}</th><th scope="col">{t('admin.catalog.house')}</th><th scope="col"><span className="sr-only">{t('admin.actions')}</span></th></tr></thead>
            <tbody>
              {data.items.map((f) => (
                <tr key={f.id} className="border-t border-line">
                  <th scope="row" className="py-2 font-normal">{f.name}<span className="block text-xs text-muted">{f.id}</span></th>
                  <td>{f.brand}</td>
                  <td className="space-x-2">
                    {(NEXT[f.status] ?? []).map((n) => (
                      <Button key={n} type="button" variant="secondary" onClick={() => void move(f.id, n)}>{t(MOVE_KEY[n])}<span className="sr-only"> {f.name}</span></Button>
                    ))}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {data.items.length === 0 && <p className="mt-3 text-sm">{t('admin.none')}</p>}
          <Pager page={data.page} pageSize={data.pageSize} total={data.total} onPage={(p) => void load(p)} />
        </>
      )}
      <h2 className="mt-8 text-xl font-semibold">{t('admin.review.mergeTitle')}</h2>
      <form onSubmit={(e) => void merge(e)} className="mt-2 flex flex-wrap items-end gap-3">
        <TextField label={t('admin.review.duplicateId')} value={mergeFrom} onChange={(e) => setMergeFrom(e.target.value)} maxLength={200} required />
        <TextField label={t('admin.review.targetId')} value={mergeInto} onChange={(e) => setMergeInto(e.target.value)} maxLength={200} required />
        <Button type="submit">{t('admin.review.merge')}</Button>
      </form>
      <h2 className="mt-8 text-xl font-semibold">{t('admin.review.qualityTitle')}</h2>
      <Button type="button" variant="secondary" onClick={() => void showQuality()}>{t('admin.review.qualityButton')}</Button>
      {quality && (
        <dl className="mt-3 grid max-w-md grid-cols-2 gap-y-1 text-sm">
          <dt>{t('admin.review.q.v1')}</dt><dd>{quality.v1Records}</dd>
          <dt>{t('admin.review.q.v2')}</dt><dd>{quality.v2Records}</dd>
          <dt>{t('admin.review.q.missing')}</dt><dd>{quality.missingInV2}</dd>
          <dt>{t('admin.review.q.noSource')}</dt><dd>{quality.withoutSource.length}</dd>
          <dt>{t('admin.review.q.duplicates')}</dt><dd>{quality.duplicateCandidates.length}</dd>
          <dt>{t('admin.review.q.unmapped')}</dt><dd>{quality.recordsWithUnmappedNotes}</dd>
          <dt>{t('admin.review.q.stale')}</dt><dd>{quality.staleCacheEntries}</dd>
        </dl>
      )}
    </div>
  );
}
