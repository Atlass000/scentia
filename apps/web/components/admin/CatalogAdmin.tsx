'use client';

import Link from 'next/link';
import { useRouter, useSearchParams } from 'next/navigation';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { callApi } from '@/client/api';
import { Pager } from '@/components/admin/Pager';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Row = { id: string; name: string; house: string; status: string; updatedAt: string };
type Page = { items: Row[]; page: number; pageSize: number; total: number };
type Detail = { id: string; name: string; house: string; year: number | null; concentration: string | null; gender: string | null; category: string | null; family: string | null; description: string | null; status: string; sources: string[] };

export function CatalogAdmin() {
  const id = useSearchParams().get('id');
  return id ? <FragranceEditor id={id} /> : <FragranceList />;
}

function FragranceList() {
  const { t } = useI18n();
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');
  const [data, setData] = useState<Page | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(async (p: number) => {
    const r = await callApi('GET', `/api/v1/admin/fragrances?page=${p}&query=${encodeURIComponent(query)}&status=${status}`);
    if (r.ok) { setData(r.data as Page); setFailed(false); } else setFailed(true);
  }, [query, status]);

  useEffect(() => {
    // Initial load of the first page.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load(1);
  }, [load]);

  return (
    <div>
      <h1 className="text-3xl font-semibold tracking-tight">{t('admin.nav.catalog')}</h1>
      <form role="search" onSubmit={(e: FormEvent) => { e.preventDefault(); void load(1); }} className="mt-4 flex flex-wrap items-end gap-3">
        <TextField label={t('admin.search')} value={query} onChange={(e) => setQuery(e.target.value)} maxLength={100} />
        <div className="flex flex-col gap-1">
          <label htmlFor="status" className="text-sm font-medium">{t('admin.catalog.status')}</label>
          <select id="status" value={status} onChange={(e) => setStatus(e.target.value)} className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-3 text-base">
            <option value="">{t('admin.all')}</option>
            <option value="published">{t('admin.catalog.published')}</option>
            <option value="hidden">{t('admin.catalog.hidden')}</option>
          </select>
        </div>
        <Button type="submit">{t('admin.searchButton')}</Button>
      </form>
      {failed && <div className="mt-3"><Alert kind="error">{t('account.loadError')}</Alert></div>}
      {data && (
        <>
          <table className="mt-4 w-full text-left text-sm">
            <caption className="sr-only">{t('admin.nav.catalog')}</caption>
            <thead><tr><th scope="col" className="py-1">{t('admin.catalog.name')}</th><th scope="col">{t('admin.catalog.house')}</th><th scope="col">{t('admin.catalog.status')}</th><th scope="col"><span className="sr-only">{t('admin.actions')}</span></th></tr></thead>
            <tbody>
              {data.items.map((f) => (
                <tr key={f.id} className="border-t border-line">
                  <th scope="row" className="py-2 font-normal">{f.name}</th>
                  <td>{f.house}</td>
                  <td>{f.status === 'hidden' ? t('admin.catalog.hidden') : t('admin.catalog.published')}</td>
                  <td><Link className="underline underline-offset-4" href={`/admin/catalog?id=${encodeURIComponent(f.id)}`}>{t('admin.edit')}<span className="sr-only"> {f.name}</span></Link></td>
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

function FragranceEditor({ id }: { id: string }) {
  const { t } = useI18n();
  const router = useRouter();
  const [d, setD] = useState<Detail | null>(null);
  const [missing, setMissing] = useState(false);
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async () => {
    const r = await callApi('GET', `/api/v1/admin/fragrances/${encodeURIComponent(id)}`);
    if (r.ok) setD(r.data as Detail); else setMissing(true);
  }, [id]);

  useEffect(() => {
    // Initial load of the record.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  if (missing) return <Alert kind="error">{t('admin.notFound')}</Alert>;
  if (!d) return <p role="status">{t('account.loading')}</p>;

  const set = (field: keyof Detail) => (e: { target: { value: string } }) => setD({ ...d, [field]: e.target.value });

  async function save(e: FormEvent) {
    e.preventDefault();
    setMsg(null);
    if (!d) return;
    const body = {
      name: d.name, house: d.house, year: d.year === null || String(d.year) === '' ? null : Number(d.year),
      concentration: d.concentration, gender: d.gender || null, category: d.category || null, family: d.family, description: d.description,
    };
    const r = await callApi('PUT', `/api/v1/admin/fragrances/${encodeURIComponent(id)}`, body);
    if (r.ok) { setMsg({ kind: 'success', text: t('admin.saved') }); await load(); return; }
    const errors = (r.data as { errors?: string[] } | null)?.errors;
    setMsg({ kind: 'error', text: errors?.join(' ') ?? t('errors.generic') });
  }

  async function toggle() {
    if (!d) return;
    const r = await callApi('POST', `/api/v1/admin/fragrances/${encodeURIComponent(id)}/${d.status === 'hidden' ? 'unhide' : 'hide'}`);
    // Only the status changes; text typed into the form but not saved yet is kept.
    if (r.ok) setD((cur) => (cur ? { ...cur, status: cur.status === 'hidden' ? 'published' : 'hidden' } : cur));
    else setMsg({ kind: 'error', text: t('errors.generic') });
  }

  const hidden = d.status === 'hidden';
  return (
    <div>
      <p><Link href="/admin/catalog" className="text-sm underline underline-offset-4" onClick={(ev) => { ev.preventDefault(); router.push('/admin/catalog'); }}>{t('admin.back')}</Link></p>
      <h1 className="mt-2 text-3xl font-semibold tracking-tight">{d.name}</h1>
      <p className="mt-1 text-sm text-muted">{d.id} · {hidden ? t('admin.catalog.hidden') : t('admin.catalog.published')} · {d.sources.join(', ')}</p>
      <Button type="button" variant="secondary" onClick={toggle} className="mt-3">{hidden ? t('admin.unhide') : t('admin.hide')}</Button>
      {msg && <div className="mt-3"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      <form onSubmit={save} className="mt-4 grid max-w-xl gap-3">
        <TextField label={t('admin.catalog.name')} value={d.name} onChange={set('name')} maxLength={200} required />
        <TextField label={t('admin.catalog.house')} value={d.house} onChange={set('house')} maxLength={200} required />
        <TextField label={t('admin.catalog.year')} type="number" value={d.year ?? ''} onChange={set('year')} />
        <TextField label={t('admin.catalog.concentration')} value={d.concentration ?? ''} onChange={set('concentration')} maxLength={64} />
        <TextField label={t('admin.catalog.gender')} value={d.gender ?? ''} onChange={set('gender')} hint={t('admin.catalog.genderHint')} maxLength={16} />
        <TextField label={t('admin.catalog.category')} value={d.category ?? ''} onChange={set('category')} hint={t('admin.catalog.categoryHint')} maxLength={16} />
        <TextField label={t('admin.catalog.family')} value={d.family ?? ''} onChange={set('family')} maxLength={64} />
        <div className="flex flex-col gap-1">
          <label htmlFor="desc" className="text-sm font-medium">{t('admin.catalog.description')}</label>
          <textarea id="desc" value={d.description ?? ''} onChange={set('description')} maxLength={4000} rows={5} className="rounded-control border border-line-strong bg-surface-raised px-3 py-2 text-base" />
        </div>
        <Button type="submit" className="self-start">{t('admin.save')}</Button>
      </form>
    </div>
  );
}
