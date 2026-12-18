'use client';

import Link from 'next/link';
import { useEffect, useRef, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import {
  intensities,
  maxAvoidNotes,
  maxNotes,
  seasons,
  type Intensity,
  type NotesResponse,
  type SearchResponse,
  type Season,
} from '@/client/catalog';
import { clearPendingSearch, savePendingSearch, takePendingSearch } from '@/client/pendingSearch';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';

type Preference = 'both' | 'niche' | 'designer';
type State =
  | { kind: 'idle' }
  | { kind: 'loading' }
  | { kind: 'error'; message: string; signUp: boolean }
  | { kind: 'done'; data: SearchResponse };

const preferences: readonly Preference[] = ['both', 'niche', 'designer'];

export function Finder({ families, notes }: NotesResponse) {
  const { t, locale } = useI18n();
  const [chosen, setChosen] = useState<string[]>([]);
  const [avoid, setAvoid] = useState<string[]>([]);
  const [intensity, setIntensity] = useState<Intensity | ''>('');
  const [season, setSeason] = useState<Season | ''>('');
  const [preference, setPreference] = useState<Preference>('both');
  const [state, setState] = useState<State>({ kind: 'idle' });
  const [restored, setRestored] = useState(false);
  const latest = useRef(0);
  const nameOf = new Map(notes.map((n) => [n.id, n.name]));

  // A visitor who ran out of free searches gets their selection back here (after signing in, or later).
  // Only known values are taken; the search itself is not run, because that would spend a search nobody asked for.
  useEffect(() => {
    const saved = takePendingSearch();
    if (!saved) return;
    const known = new Set(notes.map((n) => n.id));
    const wanted = saved.notes.filter((id) => known.has(id)).slice(0, maxNotes);
    if (wanted.length === 0) return;
    const restore = () => {
      setChosen(wanted);
      setAvoid(saved.avoid.filter((id) => known.has(id) && !wanted.includes(id)).slice(0, maxAvoidNotes));
      setIntensity((intensities as readonly string[]).includes(saved.intensity) ? (saved.intensity as Intensity) : '');
      setSeason((seasons as readonly string[]).includes(saved.season) ? (saved.season as Season) : '');
      setPreference(preferences.find((p) => p === saved.preference) ?? 'both');
      setRestored(true);
    };
    restore();
  }, [notes]);

  function toggle(id: string) {
    setChosen((current) =>
      current.includes(id) ? current.filter((x) => x !== id) : current.length < maxNotes ? [...current, id] : current,
    );
    setAvoid((current) => current.filter((x) => x !== id)); // a note cannot be wanted and avoided
  }

  function toggleAvoid(id: string) {
    setAvoid((current) =>
      current.includes(id) ? current.filter((x) => x !== id) : current.length < maxAvoidNotes ? [...current, id] : current,
    );
  }

  async function search(event: React.FormEvent) {
    event.preventDefault();
    if (chosen.length === 0) return;
    const ticket = ++latest.current;
    setState({ kind: 'loading' });
    const query = new URLSearchParams({ notes: chosen.join(','), preference, lang: locale });
    if (avoid.length > 0) query.set('avoid', avoid.join(','));
    if (intensity) query.set('intensity', intensity);
    if (season) query.set('season', season);
    const result = await callApi('GET', `/api/v1/fragrances/search?${query.toString()}`);
    if (ticket !== latest.current) return; // a newer search replaced this one
    if (!result.ok) {
      const error = errorOf(result);
      if (error.signUp) {
        savePendingSearch({ notes: chosen, avoid, intensity, season, preference });
      }
      setRestored(false);
      setState({ kind: 'error', ...error });
      return;
    }
    clearPendingSearch();
    setRestored(false);
    setState({ kind: 'done', data: result.data as SearchResponse });
  }

  // 429 from the plan limit carries a reason; 429 from the address rate limit does not.
  // A visitor without an account who hits a limit is asked to create one (signUp).
  function errorOf(result: { status: number; data: unknown }): { message: string; signUp: boolean } {
    if (result.status !== 429) return { message: t('finder.error'), signUp: false };
    const data = result.data as { reason?: string; anonymous?: boolean } | null;
    if (data?.anonymous && data.reason === 'visitor_monthly') return { message: t('finder.limitVisitorMonthly'), signUp: true };
    if (data?.anonymous && data.reason) return { message: t('finder.limitAnon'), signUp: true };
    if (data?.reason === 'monthly') return { message: t('finder.limitMonthly'), signUp: false };
    if (data?.reason === 'daily') return { message: t('finder.limitDaily'), signUp: false };
    return { message: problemText({ ok: false, status: 429, data }, t), signUp: false };
  }

  const quota = state.kind === 'done' ? state.data.quota : null;
  const quotaLeft = quota ? (quota.anonymous ? quota.remainingThisMonth ?? quota.remainingToday : quota.remainingToday) : null;

  const full = chosen.length >= maxNotes;

  return (
    <form onSubmit={search} className="mt-4 space-y-8">
      <p className="text-muted">{t('finder.intro', { max: maxNotes })}</p>
      {restored && <Alert kind="info">{t('finder.restored')}</Alert>}

      <section aria-labelledby="chosen-heading">
        <h2 id="chosen-heading" className="text-lg font-semibold">{t('finder.chosen')}</h2>
        <p className="mt-1 text-sm text-muted" role="status">
          {t('finder.counter', { count: chosen.length, max: maxNotes })}
        </p>
        {chosen.length === 0 ? (
          <p className="mt-2 text-sm">{t('finder.noneChosen')}</p>
        ) : (
          <ul className="mt-2 flex flex-wrap gap-2">
            {chosen.map((id) => (
              <li key={id}>
                <button
                  type="button"
                  onClick={() => toggle(id)}
                  aria-label={t('finder.remove', { note: nameOf.get(id) ?? id })}
                  className="inline-flex min-h-11 items-center gap-2 rounded-control bg-brand px-3 text-sm text-brand-fg"
                >
                  {nameOf.get(id) ?? id} <span aria-hidden="true">×</span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section aria-labelledby="notes-heading" className="space-y-5">
        <h2 id="notes-heading" className="text-lg font-semibold">{t('finder.notesHeading')}</h2>
        {families.map((family) => (
          <fieldset key={family.id}>
            <legend className="text-sm font-medium text-muted">{family.name}</legend>
            <div className="mt-2 flex flex-wrap gap-2">
              {notes
                .filter((n) => n.family === family.id)
                .map((n) => {
                  const on = chosen.includes(n.id);
                  return (
                    <button
                      key={n.id}
                      type="button"
                      aria-pressed={on}
                      disabled={full && !on}
                      onClick={() => toggle(n.id)}
                      className={`min-h-11 rounded-control border px-3 text-sm disabled:opacity-50 ${
                        on ? 'border-brand bg-brand text-brand-fg' : 'border-line-strong bg-surface-raised text-ink hover:bg-surface'
                      }`}
                    >
                      {n.name}
                    </button>
                  );
                })}
            </div>
          </fieldset>
        ))}
      </section>

      <details className="rounded-control border border-line p-4">
        <summary className="min-h-11 cursor-pointer text-lg font-semibold">{t('finder.avoidHeading')}</summary>
        <p className="mt-2 text-sm text-muted">{t('finder.avoidHint', { max: maxAvoidNotes })}</p>
        <p className="mt-1 text-sm text-muted" role="status">{t('finder.avoidCount', { count: avoid.length, max: maxAvoidNotes })}</p>
        <div className="mt-3 flex flex-wrap gap-2">
          {notes.map((n) => {
            const on = avoid.includes(n.id);
            return (
              <button
                key={n.id}
                type="button"
                aria-pressed={on}
                disabled={chosen.includes(n.id) || (avoid.length >= maxAvoidNotes && !on)}
                onClick={() => toggleAvoid(n.id)}
                className={`min-h-11 rounded-control border px-3 text-sm disabled:opacity-50 ${
                  on ? 'border-danger bg-danger text-brand-fg' : 'border-line-strong bg-surface-raised text-ink hover:bg-surface'
                }`}
              >
                {n.name}
              </button>
            );
          })}
        </div>
      </details>

      <fieldset>
        <legend className="text-lg font-semibold">{t('finder.filters')}</legend>
        <div className="mt-2 flex flex-wrap gap-6">
          <label className="flex flex-col gap-1 text-sm">
            {t('finder.intensity')}
            <select
              value={intensity}
              onChange={(e) => setIntensity(e.target.value as Intensity | '')}
              className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-3"
            >
              <option value="">{t('finder.any')}</option>
              {intensities.map((v) => <option key={v} value={v}>{t(`intensity.${v}`)}</option>)}
            </select>
          </label>
          <label className="flex flex-col gap-1 text-sm">
            {t('finder.season')}
            <select
              value={season}
              onChange={(e) => setSeason(e.target.value as Season | '')}
              className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-3"
            >
              <option value="">{t('finder.any')}</option>
              {seasons.map((v) => <option key={v} value={v}>{t(`season.${v}`)}</option>)}
            </select>
          </label>
        </div>
        <p className="mt-2 max-w-prose text-sm text-muted">{t('finder.filterNote')}</p>
      </fieldset>

      <fieldset>
        <legend className="text-lg font-semibold">{t('finder.preference')}</legend>
        <div className="mt-2 flex flex-wrap gap-4">
          {preferences.map((value) => (
            <label key={value} className="flex min-h-11 items-center gap-2">
              <input
                type="radio"
                name="preference"
                value={value}
                checked={preference === value}
                onChange={() => setPreference(value)}
                className="size-5"
              />
              {t(`pref.${value}`)}
            </label>
          ))}
        </div>
      </fieldset>

      <Button type="submit" disabled={chosen.length === 0 || state.kind === 'loading'}>{t('finder.submit')}</Button>

      <div aria-live="polite" className="space-y-4">
        {state.kind === 'loading' && <p role="status">{t('finder.loading')}</p>}
        {state.kind === 'error' && (
          <Alert kind="error">
            <p>{state.message}</p>
            {state.signUp && (
              <>
                <p className="mt-2 flex flex-wrap gap-x-4 gap-y-2">
                  <Link href="/register" className="font-medium underline">{t('nav.register')}</Link>
                  <Link href="/login" className="underline">{t('nav.signIn')}</Link>
                </p>
                <p className="mt-2">{t('finder.savedForLater')}</p>
              </>
            )}
          </Alert>
        )}
        {quota && quotaLeft !== null && quotaLeft < 1_000_000 && (
          <p className="text-sm text-muted">
            {t(quota.anonymous ? 'finder.quotaAnon' : 'finder.quota', { count: quotaLeft })}
          </p>
        )}
        {state.kind === 'done' && state.data.results.length === 0 && <p>{t('finder.empty')}</p>}
        {state.kind === 'done' && state.data.results.length > 0 && (
          <section aria-labelledby="results-heading">
            <h2 id="results-heading" className="text-lg font-semibold">
              {t('finder.found', { count: state.data.results.length })}
            </h2>
            <ol className="mt-3 space-y-3">
              {state.data.results.map((r) => (
                <li key={r.fragrance.id} className="rounded-control border border-line bg-surface-raised p-4">
                  <Link href={`/${locale}/fragrance/${r.fragrance.id}`} className="text-lg font-medium underline underline-offset-4">
                    {r.fragrance.name}
                  </Link>
                  <p className="text-sm text-muted">{r.fragrance.house}</p>
                  <p className="mt-1 text-sm">
                    {t('finder.match', { percent: Math.round(r.score * 100) })}
                    {r.matchedNoteIds.length > 0 &&
                      ` · ${t('finder.matched', { notes: r.matchedNoteIds.map((id) => nameOf.get(id) ?? id).join(', ') })}`}
                  </p>
                  {r.intensity && <p className="text-sm text-muted">{t('finder.intensityShown', { value: t(`intensity.${r.intensity}`) })}</p>}
                  {r.seasonsEstimated.length > 0 && (
                    <p className="text-sm text-muted">
                      {t('finder.seasonsShown', { seasons: r.seasonsEstimated.map((v) => t(`season.${v}`)).join(', ') })}
                    </p>
                  )}
                </li>
              ))}
            </ol>
          </section>
        )}
      </div>
    </form>
  );
}
