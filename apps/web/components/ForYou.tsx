'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import type { FragranceDto } from '@/client/catalog';
import { Alert } from '@/components/ui/Alert';
import { ButtonLink } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';

type Item = { score: number; sharedNoteIds: string[]; becauseOf: { id: string; name: string }[]; fragrance: FragranceDto };
type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'done'; items: Item[]; names: Map<string, string> };

export function ForYou() {
  const { t, locale } = useI18n();
  const [state, setState] = useState<State>({ kind: 'loading' });

  useEffect(() => {
    let cancelled = false;
    Promise.all([
      callApi('GET', `/api/v1/me/recommendations?limit=10&lang=${locale}`),
      callApi('GET', `/api/v1/notes?lang=${locale}`),
    ]).then(([rec, notes]) => {
      if (cancelled) return;
      if (!rec.ok) return setState({ kind: 'error' });
      const names = new Map<string, string>();
      if (notes.ok) for (const n of (notes.data as { notes: { id: string; name: string }[] }).notes) names.set(n.id, n.name);
      setState({ kind: 'done', items: (rec.data as { results: Item[] }).results, names });
    });
    return () => {
      cancelled = true;
    };
  }, [locale]);

  if (state.kind === 'loading') return <p className="mt-6" role="status">{t('foryou.loading')}</p>;
  if (state.kind === 'error') return <div className="mt-6"><Alert kind="error">{t('foryou.error')}</Alert></div>;
  if (state.items.length === 0) {
    return (
      <div className="mt-6 space-y-4">
        <p>{t('foryou.empty')}</p>
        <ButtonLink href={`/${locale}/finder`}>{t('foryou.toFinder')}</ButtonLink>
      </div>
    );
  }

  return (
    <ol className="mt-6 space-y-3">
      {state.items.map((r) => (
        <li key={r.fragrance.id} className="rounded-control border border-line bg-surface-raised p-4">
          <Link href={`/${locale}/fragrance/${r.fragrance.id}`} className="text-lg font-medium underline underline-offset-4">
            {r.fragrance.name}
          </Link>
          <p className="text-sm text-muted">{r.fragrance.house}</p>
          {r.becauseOf.length > 0 && (
            <p className="mt-1 text-sm">{t('foryou.because', { names: r.becauseOf.map((b) => b.name).join(', ') })}</p>
          )}
          {r.sharedNoteIds.length > 0 && (
            <p className="text-sm text-muted">
              {t('foryou.shared', { notes: r.sharedNoteIds.map((id) => state.names.get(id) ?? id).join(', ') })}
            </p>
          )}
        </li>
      ))}
    </ol>
  );
}
