'use client';

import Link from 'next/link';
import { useRef, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { maxNotes, type NotesResponse, type SearchResponse } from '@/client/catalog';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';

type Preference = 'both' | 'niche' | 'designer';
type State =
  | { kind: 'idle' }
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'done'; data: SearchResponse };

export function Finder({ families, notes }: NotesResponse) {
  const { t, locale } = useI18n();
  const [chosen, setChosen] = useState<string[]>([]);
  const [preference, setPreference] = useState<Preference>('both');
  const [state, setState] = useState<State>({ kind: 'idle' });
  const latest = useRef(0);
  const nameOf = new Map(notes.map((n) => [n.id, n.name]));

  function toggle(id: string) {
    setChosen((current) =>
      current.includes(id) ? current.filter((x) => x !== id) : current.length < maxNotes ? [...current, id] : current,
    );
  }

  async function search(event: React.FormEvent) {
    event.preventDefault();
    if (chosen.length === 0) return;
    const ticket = ++latest.current;
    setState({ kind: 'loading' });
    const query = new URLSearchParams({ notes: chosen.join(','), preference, lang: locale });
    const result = await callApi('GET', `/api/v1/fragrances/search?${query.toString()}`);
    if (ticket !== latest.current) return; // a newer search replaced this one
    if (!result.ok) {
      setState({ kind: 'error', message: errorText(result) });
      return;
    }
    setState({ kind: 'done', data: result.data as SearchResponse });
  }

  // 429 from the plan limit carries a reason; 429 from the address rate limit does not.
  function errorText(result: { status: number; data: unknown }) {
    if (result.status !== 429) return t('finder.error');
    const data = result.data as { reason?: string; anonymous?: boolean } | null;
    if (data?.anonymous) return t('finder.limitAnon');
    if (data?.reason === 'monthly') return t('finder.limitMonthly');
    if (data?.reason === 'daily') return t('finder.limitDaily');
    return problemText({ ok: false, status: 429, data }, t);
  }

  const full = chosen.length >= maxNotes;

  return (
    <form onSubmit={search} className="mt-4 space-y-8">
      <p className="text-muted">{t('finder.intro', { max: maxNotes })}</p>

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

      <fieldset>
        <legend className="text-lg font-semibold">{t('finder.preference')}</legend>
        <div className="mt-2 flex flex-wrap gap-4">
          {(['both', 'niche', 'designer'] as const).map((value) => (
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
            {state.message}{' '}
            {state.message === t('finder.limitAnon') && <Link href="/register" className="underline">{t('nav.register')}</Link>}
          </Alert>
        )}
        {state.kind === 'done' && state.data.quota.remainingToday < 1_000_000 && (
          <p className="text-sm text-muted">
            {t(state.data.quota.anonymous ? 'finder.quotaAnon' : 'finder.quota', { count: state.data.quota.remainingToday })}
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
                </li>
              ))}
            </ol>
          </section>
        )}
      </div>
    </form>
  );
}
