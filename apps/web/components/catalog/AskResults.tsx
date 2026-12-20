import Link from 'next/link';
import type { AskResponse } from '@/client/catalog';
import type { Locale } from '@/i18n/config';
import { getT } from '@/i18n/server';

const valueKeys = {
  winter: 'catalog.value.winter', summer: 'catalog.value.summer', spring: 'catalog.value.spring', autumn: 'catalog.value.autumn',
  light: 'catalog.value.light', moderate: 'catalog.value.moderate', strong: 'catalog.value.strong',
  feminine: 'catalog.value.feminine', masculine: 'catalog.value.masculine', unisex: 'catalog.value.unisex',
  niche: 'catalog.value.niche', designer: 'catalog.value.designer',
} as const;

const kindKeys = {
  note: 'catalog.kind.note', family: 'catalog.kind.family', season: 'catalog.kind.season',
  intensity: 'catalog.kind.intensity', gender: 'catalog.kind.gender', preference: 'catalog.kind.preference',
} as const;

/** What the sentence parser understood, then the matches. Meaning is carried by words, never by colour alone. */
export async function AskResults({ data, lang, ask, skip }: { data: AskResponse; lang: Locale; ask: string; skip: string[] }) {
  const { t } = await getT();
  const valueLabel = (kind: string, value: string, label: string) => {
    const key = valueKeys[value.toLowerCase() as keyof typeof valueKeys];
    return kind !== 'note' && kind !== 'family' && key ? t(key) : label;
  };
  const removeHref = (key: string) => `/${lang}/catalog?${new URLSearchParams({ ask, skip: [...skip, key].join(',') }).toString()}`;
  return (
    <section aria-label={t('catalog.understood')} className="mt-4" data-testid="ask-results">
      {data.understood.length > 0 && (
        <>
          <h2 className="text-sm font-medium">{t('catalog.understood')}</h2>
          <ul className="mt-2 flex flex-wrap gap-2">
            {data.understood.map((p) => {
              const name = valueLabel(p.kind, p.value, p.label);
              return (
                <li key={p.key} className="flex items-center gap-1 rounded-control border border-line-strong pl-3 text-sm">
                  <span>
                    <span className="text-muted">{t(kindKeys[p.kind])}: </span>
                    {p.negated ? t('catalog.avoided', { name }) : name}
                  </span>
                  <Link
                    href={removeHref(p.key)}
                    aria-label={t('catalog.removePart', { name: p.negated ? t('catalog.avoided', { name }) : name })}
                    className="inline-flex min-h-11 min-w-11 items-center justify-center text-muted hover:text-fg"
                  >
                    <span aria-hidden="true">×</span>
                  </Link>
                </li>
              );
            })}
          </ul>
        </>
      )}
      {data.unknown.length > 0 && <p className="mt-2 text-sm text-muted">{t('catalog.unknownWords', { words: data.unknown.join(', ') })}</p>}
      {data.level === 'none' && <p className="mt-3 text-sm" role="status">{t('catalog.askNothing')}</p>}
      {data.level === 'needs_note' && <p className="mt-3 text-sm" role="status">{t('catalog.needsNote')}</p>}
      {data.level === 'needs_note' && data.suggestions.length > 0 && (
        <div className="mt-3" data-testid="ask-suggestions">
          <h3 className="text-sm font-medium">{t('catalog.suggestHeading')}</h3>
          <ul className="mt-2 flex flex-wrap gap-2">
            {data.suggestions.map((s) => (
              <li key={s.id}>
                <Link
                  href={`/${lang}/catalog?${new URLSearchParams({ ask: `${ask} ${s.name}`.slice(0, 200) }).toString()}`}
                  className="inline-flex min-h-11 items-center rounded-control border border-line-strong px-3 text-sm hover:border-ink hover:text-accent"
                >
                  {s.name}
                </Link>
              </li>
            ))}
          </ul>
          <p className="mt-1 text-xs text-muted">{t('catalog.suggestNote')}</p>
        </div>
      )}
      {data.results.length > 0 && (
        <>
          <p className="mt-4 text-sm text-muted">{t('catalog.askResults', { count: data.results.length })}</p>
          <ul className="mt-3 grid gap-3 sm:grid-cols-2">
            {data.results.map((r) => (
              <li key={r.fragrance.id} className="border-t border-line py-4">
                <Link href={`/${lang}/fragrance/${r.fragrance.id}`} className="inline-flex min-h-11 items-center font-medium underline-offset-4 hover:underline">{r.fragrance.name}</Link>
                <p className="text-sm text-muted">{r.fragrance.house}</p>
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}
