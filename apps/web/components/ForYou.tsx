'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import type { FragranceDto } from '@/client/catalog';
import { Alert } from '@/components/ui/Alert';
import { ButtonLink } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';
import type { TFunction } from '@/i18n/translate';

type Reason = { code: string; ids: string[]; estimated: boolean };
type Item = { score: number; sharedNoteIds: string[]; becauseOf: { id: string; name: string }[]; reasons: Reason[]; fragrance: FragranceDto };
type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'done'; items: Item[]; names: Map<string, string>; families: Map<string, string> };

export function ForYou({ refresh = 0 }: { refresh?: number }) {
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
      const families = new Map<string, string>();
      if (notes.ok) {
        const data = notes.data as { notes: { id: string; name: string }[]; families: { id: string; name: string }[] };
        for (const n of data.notes) names.set(n.id, n.name);
        for (const f of data.families) families.set(f.id, f.name);
      }
      setState({ kind: 'done', items: (rec.data as { results: Item[] }).results, names, families });
    });
    return () => {
      cancelled = true;
    };
  }, [locale, refresh]);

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
          <ul className="mt-1 space-y-0.5 text-sm">
            {r.reasons.map((reason) => (
              <li key={reason.code} className={reason.code === 'shared_notes' ? 'text-muted' : undefined}>
                {reasonText(reason, r, state.names, state.families, t)}
              </li>
            ))}
          </ul>
        </li>
      ))}
    </ol>
  );
}

function reasonText(
  reason: Reason, item: Item, names: Map<string, string>, families: Map<string, string>, t: TFunction,
): string {
  const notes = reason.ids.map((id) => names.get(id) ?? id).join(', ');
  switch (reason.code) {
    case 'liked_note':
      return t('foryou.reason.likedNote', { notes });
    case 'liked_family':
      return t('foryou.reason.family', { families: reason.ids.map((id) => families.get(id) ?? id).join(', ') });
    case 'matches_strength':
      return t('foryou.reason.strength');
    case 'matches_season':
      return t('foryou.reason.season', { seasons: reason.ids.map((s) => seasonLabel(s, t)).join(', ') });
    case 'similar_to_favorite':
      return t('foryou.because', { names: item.becauseOf.map((b) => b.name).join(', ') });
    default:
      return t('foryou.shared', { notes });
  }
}

function seasonLabel(id: string, t: TFunction): string {
  const keys = { spring: 'taste.q2.spring', summer: 'taste.q2.summer', autumn: 'taste.q2.autumn', winter: 'taste.q2.winter' } as const;
  return id in keys ? t(keys[id as keyof typeof keys]) : id;
}
