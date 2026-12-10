'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { useI18n } from '@/i18n/client';

type Usage = { plan: string; dailyLimit: number; usedToday: number; monthlyLimit: number; usedThisMonth: number; favoritesLimit: number; favoritesCount: number };
type Favorite = { fragranceId: string; name: string; house: string };
type HistoryItem = { id: string; noteIds: string[]; preference: string; createdAt: string; results: { id: string; name: string; house: string }[] };

const unlimited = (n: number) => n >= 1_000_000;

export function AccountLibrary() {
  const { t, locale } = useI18n();
  const [usage, setUsage] = useState<Usage | null>(null);
  const [favorites, setFavorites] = useState<Favorite[] | null>(null);
  const [history, setHistory] = useState<HistoryItem[] | null>(null);
  const [noteNames, setNoteNames] = useState<Map<string, string>>(new Map());
  const [failed, setFailed] = useState(false);

  const load = useCallback(async () => {
    const [u, f, h, n] = await Promise.all([
      callApi('GET', '/api/v1/me/usage'),
      callApi('GET', '/api/v1/me/favorites'),
      callApi('GET', '/api/v1/me/history'),
      callApi('GET', `/api/v1/notes?lang=${locale}`),
    ]);
    if (!u.ok || !f.ok || !h.ok) return setFailed(true);
    setUsage(u.data as Usage);
    setFavorites((f.data as { items: Favorite[] }).items);
    setHistory((h.data as { items: HistoryItem[] }).items);
    if (n.ok) setNoteNames(new Map((n.data as { notes: { id: string; name: string }[] }).notes.map((x) => [x.id, x.name])));
  }, [locale]);

  useEffect(() => {
    // Initial load of the account sections from the API.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  async function removeFavorite(id: string) {
    await callApi('DELETE', `/api/v1/me/favorites/${encodeURIComponent(id)}`);
    await load();
  }

  async function deleteEntry(id: string) {
    await callApi('DELETE', `/api/v1/me/history/${encodeURIComponent(id)}`);
    await load();
  }

  async function clearHistory() {
    await callApi('DELETE', '/api/v1/me/history');
    await load();
  }

  const lim = (n: number) => (unlimited(n) ? t('account.unlimited') : String(n));

  return (
    <Container narrow>
      {failed && <Alert kind="error">{t('account.loadError')}</Alert>}

      {usage && (
        <section aria-labelledby="usage-h" className="mt-2">
          <h2 id="usage-h" className="text-xl font-semibold">{t('account.usage.title')}</h2>
          <p className="mt-2 text-sm">
            {t('account.usage.line', {
              plan: usage.plan,
              used: usage.usedToday,
              limit: lim(usage.dailyLimit),
              usedMonth: usage.usedThisMonth,
              monthLimit: lim(usage.monthlyLimit),
              fav: usage.favoritesCount,
              favLimit: lim(usage.favoritesLimit),
            })}
          </p>
        </section>
      )}

      {favorites && (
        <section aria-labelledby="fav-h" className="mt-8">
          <h2 id="fav-h" className="text-xl font-semibold">{t('account.fav.title')}</h2>
          {favorites.length === 0 ? (
            <p className="mt-2 text-sm">{t('account.fav.none')}</p>
          ) : (
            <ul className="mt-2 space-y-2">
              {favorites.map((f) => (
                <li key={f.fragranceId} className="flex items-center justify-between gap-3 rounded-control border border-line bg-surface-raised p-3">
                  <span>
                    <Link href={`/${locale}/fragrance/${f.fragranceId}`} className="underline underline-offset-4">{f.name}</Link>
                    <span className="block text-sm text-muted">{f.house}</span>
                  </span>
                  <Button type="button" variant="secondary" onClick={() => removeFavorite(f.fragranceId)} aria-label={t('account.fav.remove', { name: f.name })}>
                    <span aria-hidden="true">×</span>
                  </Button>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}

      {history && (
        <section aria-labelledby="hist-h" className="mt-8">
          <h2 id="hist-h" className="text-xl font-semibold">{t('account.hist.title')}</h2>
          {history.length === 0 ? (
            <p className="mt-2 text-sm">{t('account.hist.none')}</p>
          ) : (
            <>
              <ul className="mt-2 space-y-2">
                {history.map((h) => (
                  <li key={h.id} className="flex items-start justify-between gap-3 rounded-control border border-line bg-surface-raised p-3 text-sm">
                    <span>
                      <span className="block font-medium">{h.noteIds.map((id) => noteNames.get(id) ?? id).join(', ')}</span>
                      <span className="block text-muted">
                        {new Date(h.createdAt).toLocaleString(locale)} · {h.results.length > 0 ? t('account.hist.results', { count: h.results.length }) : t('account.hist.noResults')}
                      </span>
                    </span>
                    <Button type="button" variant="secondary" onClick={() => deleteEntry(h.id)} aria-label={t('account.hist.delete')}>
                      <span aria-hidden="true">×</span>
                    </Button>
                  </li>
                ))}
              </ul>
              <Button type="button" variant="secondary" onClick={clearHistory} className="mt-3">{t('account.hist.clear')}</Button>
            </>
          )}
        </section>
      )}

      <section aria-labelledby="export-h" className="mt-8">
        <h2 id="export-h" className="text-xl font-semibold">{t('account.export.title')}</h2>
        <p className="mt-2 text-sm">{t('account.export.text')}</p>
        <a
          href="/api/v1/me/export"
          download
          className="mt-3 inline-flex min-h-11 items-center justify-center rounded-control border border-line-strong bg-surface-raised px-4 py-2 font-medium text-ink hover:bg-surface"
        >
          {t('account.export.button')}
        </a>
      </section>
    </Container>
  );
}
