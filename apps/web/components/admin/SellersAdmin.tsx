'use client';

import { useCallback, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { MatchesAdmin } from '@/components/admin/MatchesAdmin';
import { useI18n } from '@/i18n/client';

type Seller = { id: string; name: string; siteUrl: string; status: string; offers: number; note: string | null; keepHistory: boolean };
type Variant = { id: string; concentration: string | null; edition: string | null };
type Offer = { id: string; variantId: string; sellerId: string; seller: string; url: string; price: number | null; sizeMl: number | null; freshness: string; checkedAt: string };
type FeedRun = { at: string; status: string; rows: number; updated: number; unmatched: number; rejected: number; held: number; removed: number };
type Feed = { id: string; sellerId: string; url: string; enabled: boolean; lastRunAt: string | null; lastStatus: string | null; runs: FeedRun[] };
type Offers = { variants: Variant[]; offers: Offer[] };

// Shops and their prices, typed by hand while no permitted feed exists. Pausing a shop needs the admin's password.
export function SellersAdmin() {
  const { t } = useI18n();
  const [sellers, setSellers] = useState<Seller[]>([]);
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);
  const [name, setName] = useState('');
  const [site, setSite] = useState('');
  const [note, setNote] = useState('');
  const [tab, setTab] = useState<'shops' | 'matches'>('shops');
  const [historyFor, setHistoryFor] = useState<string | null>(null);
  const [historyPassword, setHistoryPassword] = useState('');
  const [feeds, setFeeds] = useState<Feed[]>([]);
  const [feedFor, setFeedFor] = useState<string | null>(null);
  const [feedForm, setFeedForm] = useState({ url: '', enabled: true, password: '' });
  const [pausing, setPausing] = useState<string | null>(null);
  const [password, setPassword] = useState('');
  const [fragranceId, setFragranceId] = useState('');
  const [data, setData] = useState<Offers | null>(null);
  const [form, setForm] = useState({ variantId: '', sellerId: '', url: '', price: '', sizeMl: '' });

  const loadSellers = useCallback(async () => {
    const r = await callApi('GET', '/api/v1/admin/sellers');
    if (r.ok) setSellers(r.data as Seller[]); else setMsg({ kind: 'error', text: t('account.loadError') });
    const f = await callApi('GET', '/api/v1/admin/feeds');
    if (f.ok) setFeeds(f.data as Feed[]);
  }, [t]);

  useEffect(() => {
    // Initial load of the shop list.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void loadSellers();
  }, [loadSellers]);

  async function loadOffers(id: string) {
    const r = await callApi('GET', `/api/v1/admin/fragrances/${encodeURIComponent(id)}/offers`);
    if (!r.ok) {
      setData(null);
      return setMsg({ kind: 'error', text: t('admin.sellers.noFragrance') });
    }
    const d = r.data as Offers;
    setData(d);
    setForm((f) => ({ ...f, variantId: d.variants[0]?.id ?? '' }));
  }

  async function createSeller(e: React.FormEvent) {
    e.preventDefault();
    const r = await callApi('POST', '/api/v1/admin/sellers', { name, siteUrl: site, note: note || null });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.sellers.created') });
    setName('');
    setSite('');
    setNote('');
    void loadSellers();
  }

  async function setStatus(id: string, status: string) {
    const r = await callApi('POST', `/api/v1/admin/sellers/${id}/status`, { status, password });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.sellers.statusDone') });
    setPausing(null);
    setPassword('');
    void loadSellers();
  }

  async function setHistory(id: string, keep: boolean) {
    const r = await callApi('PUT', `/api/v1/admin/sellers/${id}/history`, { keep, password: historyPassword });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.sellers.historySaved') });
    setHistoryFor(null);
    setHistoryPassword('');
    void loadSellers();
  }

  async function saveFeed(e: React.FormEvent, sellerId: string) {
    e.preventDefault();
    const r = await callApi('PUT', `/api/v1/admin/sellers/${sellerId}/feed`, { url: feedForm.url || null, enabled: feedForm.enabled, password: feedForm.password });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.sellers.feedSaved') });
    setFeedFor(null);
    setFeedForm({ url: '', enabled: true, password: '' });
    void loadSellers();
  }

  async function saveOffer(e: React.FormEvent) {
    e.preventDefault();
    const r = await callApi('PUT', '/api/v1/admin/offers', {
      variantId: form.variantId, sellerId: form.sellerId, url: form.url, price: Number(form.price.replace(',', '.')), sizeMl: form.sizeMl ? Number(form.sizeMl) : null, inStock: true,
    });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.sellers.offerSaved') });
    void loadOffers(fragranceId);
  }

  async function removeOffer(id: string) {
    const r = await callApi('DELETE', `/api/v1/admin/offers/${id}`);
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    void loadOffers(fragranceId);
  }

  const active = sellers.filter((s) => s.status === 'active');
  return (
    <div>
      <h1 className="display-page">{t('admin.sellers.title')}</h1>
      <p className="mt-2 max-w-prose text-sm text-muted">{t('admin.sellers.intro')}</p>
      <div className="mt-4 flex flex-wrap gap-2" role="group" aria-label={t('admin.sellers.title')}>
        <Button type="button" variant={tab === 'shops' ? 'primary' : 'secondary'} aria-pressed={tab === 'shops'} onClick={() => setTab('shops')}>{t('admin.sellers.tabShops')}</Button>
        <Button type="button" variant={tab === 'matches' ? 'primary' : 'secondary'} aria-pressed={tab === 'matches'} onClick={() => setTab('matches')}>{t('admin.sellers.tabMatches')}</Button>
      </div>
      {tab === 'matches' ? <div className="mt-6"><MatchesAdmin /></div> : (
    <>
      {msg && <div className="mt-4"><Alert kind={msg.kind}>{msg.text}</Alert></div>}

      <h2 className="display-section mt-8">{t('admin.sellers.shops')}</h2>
      <ul className="mt-3 space-y-2" data-testid="sellers-list">
        {sellers.map((s) => (
          <li key={s.id} className="border-t border-line py-3">
            <span className="font-medium">{s.name}</span> <span className="text-sm text-muted">{s.siteUrl} · {t(s.status === 'active' ? 'admin.sellers.active' : 'admin.sellers.paused')} · {t('admin.sellers.offerCount', { count: s.offers })}</span>
            <div className="mt-2">
              <Button type="button" variant="secondary" onClick={() => setPausing(s.id)}>{t(s.status === 'active' ? 'admin.sellers.pause' : 'admin.sellers.activate')}</Button>
            </div>
            <FeedBlock feed={feeds.find((f) => f.sellerId === s.id)} onEdit={() => { const f = feeds.find((x) => x.sellerId === s.id); setFeedForm({ url: f?.url ?? '', enabled: f?.enabled ?? true, password: '' }); setFeedFor(s.id); }} />
            {feedFor === s.id && (
              <form className="mt-3 max-w-md space-y-3" onSubmit={(e) => void saveFeed(e, s.id)}>
                <TextField label={t('admin.sellers.feedUrl')} type="url" value={feedForm.url} onChange={(e) => setFeedForm({ ...feedForm, url: e.target.value })} />
                <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={feedForm.enabled} onChange={(e) => setFeedForm({ ...feedForm, enabled: e.target.checked })} />{t('admin.sellers.feedEnabled')}</label>
                <TextField label={t('admin.moderation.password')} type="password" autoComplete="current-password" value={feedForm.password} onChange={(e) => setFeedForm({ ...feedForm, password: e.target.value })} required />
                <Button type="submit">{t('admin.sellers.feedSave')}</Button>
              </form>
            )}
            <div className="mt-2 text-sm" data-testid="history-block">
              {t('admin.sellers.keepHistory', { state: t(s.keepHistory ? 'admin.sellers.historyOn' : 'admin.sellers.historyOff') })}{' '}
              {s.keepHistory || s.note ? (
                <Button type="button" variant="secondary" onClick={() => setHistoryFor(s.id)}>{t(s.keepHistory ? 'admin.sellers.historyStop' : 'admin.sellers.historyAllow')}</Button>
              ) : <span className="text-muted">{t('admin.sellers.historyNeedsNote')}</span>}
            </div>
            {historyFor === s.id && (
              <form className="mt-3 max-w-sm space-y-3" onSubmit={(e) => { e.preventDefault(); void setHistory(s.id, !s.keepHistory); }}>
                <TextField label={t('admin.moderation.password')} type="password" autoComplete="current-password" value={historyPassword} onChange={(e) => setHistoryPassword(e.target.value)} required />
                <Button type="submit">{t('admin.moderation.confirm')}</Button>
              </form>
            )}
            {pausing === s.id && (
              <form className="mt-3 max-w-sm space-y-3" onSubmit={(e) => { e.preventDefault(); void setStatus(s.id, s.status === 'active' ? 'paused' : 'active'); }}>
                <TextField label={t('admin.moderation.password')} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
                <Button type="submit">{t('admin.moderation.confirm')}</Button>
              </form>
            )}
          </li>
        ))}
      </ul>

      <form className="mt-6 max-w-md space-y-3" onSubmit={createSeller}>
        <h3 className="label-caps text-muted">{t('admin.sellers.add')}</h3>
        <TextField label={t('admin.sellers.name')} value={name} onChange={(e) => setName(e.target.value)} required />
        <TextField label={t('admin.sellers.site')} type="url" value={site} onChange={(e) => setSite(e.target.value)} required />
        <TextField label={t('admin.sellers.note')} value={note} onChange={(e) => setNote(e.target.value)} maxLength={300} />
        <Button type="submit">{t('admin.sellers.create')}</Button>
      </form>

      <h2 className="display-section mt-10">{t('admin.sellers.prices')}</h2>
      <form className="mt-3 flex max-w-md items-end gap-3" onSubmit={(e) => { e.preventDefault(); void loadOffers(fragranceId); }}>
        <TextField label={t('admin.sellers.fragranceId')} value={fragranceId} onChange={(e) => setFragranceId(e.target.value)} required />
        <Button type="submit" variant="secondary">{t('admin.sellers.load')}</Button>
      </form>
      {data && (
        <>
          <ul className="mt-4 space-y-2" data-testid="offers-list">
            {data.offers.map((o) => (
              <li key={o.id} className="border-t border-line py-2 text-sm">
                {o.seller} · {o.price ?? '-'} TRY{o.sizeMl ? ` · ${o.sizeMl} ml` : ''} · {t(`admin.sellers.fresh.${o.freshness}` as 'admin.sellers.fresh.fresh')}
                {' '}<Button type="button" variant="secondary" onClick={() => removeOffer(o.id)}>{t('admin.sellers.remove')}</Button>
              </li>
            ))}
            {data.offers.length === 0 && <li className="text-muted">{t('admin.sellers.noOffers')}</li>}
          </ul>
          <form className="mt-6 max-w-md space-y-3" onSubmit={saveOffer}>
            <label className="flex flex-col gap-1 text-sm">
              <span className="label-caps text-muted">{t('admin.sellers.variant')}</span>
              <select value={form.variantId} onChange={(e) => setForm({ ...form, variantId: e.target.value })} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink" required>
                {data.variants.map((v) => <option key={v.id} value={v.id}>{[v.concentration, v.edition].filter(Boolean).join(' ') || v.id}</option>)}
              </select>
            </label>
            <label className="flex flex-col gap-1 text-sm">
              <span className="label-caps text-muted">{t('admin.sellers.shop')}</span>
              <select value={form.sellerId} onChange={(e) => setForm({ ...form, sellerId: e.target.value })} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink" required>
                <option value="" />
                {active.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </select>
            </label>
            <TextField label={t('admin.sellers.link')} type="url" value={form.url} onChange={(e) => setForm({ ...form, url: e.target.value })} required />
            <TextField label={t('admin.sellers.price')} inputMode="decimal" value={form.price} onChange={(e) => setForm({ ...form, price: e.target.value })} required />
            <TextField label={t('admin.sellers.size')} inputMode="numeric" value={form.sizeMl} onChange={(e) => setForm({ ...form, sizeMl: e.target.value })} />
            <Button type="submit">{t('admin.sellers.savePrice')}</Button>
          </form>
        </>
      )}
    </>
      )}
    </div>
  );
}

function FeedBlock({ feed, onEdit }: { feed: Feed | undefined; onEdit: () => void }) {
  const { t } = useI18n();
  const last = feed?.runs[0];
  return (
    <div className="mt-2 text-sm" data-testid="feed-block">
      <span className="label-caps text-muted">{t('admin.sellers.feed')}: </span>
      {feed ? (
        <>
          {feed.url} · {t(feed.enabled ? 'admin.sellers.feedOn' : 'admin.sellers.feedOff')}
          {last && <> · {t('admin.sellers.feedLast', { status: last.status, rows: last.rows, updated: last.updated, unmatched: last.unmatched, rejected: last.rejected })}</>}
        </>
      ) : t('admin.sellers.feedNone')}{' '}
      <Button type="button" variant="secondary" onClick={onEdit}>{t('admin.sellers.feedEdit')}</Button>
    </div>
  );
}
