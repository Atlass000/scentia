import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { confidenceKey } from '@/client/rankings';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { isLocale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getRanking } from '@/server/catalog';
import { pageMetadata } from '@/server/seo';

const kinds = ['top', 'saved', 'rising'] as const;
type Kind = (typeof kinds)[number];
const isKind = (v: string | undefined): v is Kind => kinds.includes(v as Kind);

type Props = { params: Promise<{ lang: string }>; searchParams: Promise<{ kind?: string; page?: string; family?: string; brand?: string }> };

export async function generateMetadata({ params, searchParams }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLocale(lang)) return {};
  const query = await searchParams;
  const { t } = await getT();
  // The three plain lists are indexed through the one canonical address; filtered or numbered pages are not.
  const filtered = Boolean(query.family || query.brand || (query.page && query.page !== '1'));
  return pageMetadata({ lang, path: '/rankings', title: `${t('rankings.title')} | Scentia`, description: t('rankings.intro'), noindex: filtered });
}

export default async function RankingsPage({ params, searchParams }: Props) {
  const { lang } = await params;
  if (!isLocale(lang)) notFound();
  const query = await searchParams;
  const kind: Kind = isKind(query.kind) ? query.kind : 'top';
  const pageNumber = Math.min(Math.max(Number.parseInt(query.page ?? '1', 10) || 1, 1), 50);
  const { t } = await getT();
  const family = (query.family ?? '').slice(0, 64);
  const brand = /^[a-z0-9-]{1,64}$/.test(query.brand ?? '') ? (query.brand as string) : '';
  const ranking = await getRanking(kind, pageNumber, { family, brand });
  const filterQuery = `${family ? `&family=${encodeURIComponent(family)}` : ''}${brand ? `&brand=${encodeURIComponent(brand)}` : ''}`;
  const hasNext = ranking !== null && ranking.page * ranking.pageSize < ranking.total;

  return (
    <Container>
      <h1 className="display-page">{t('rankings.title')}</h1>
      <p className="mt-3 max-w-prose text-muted">{t('rankings.intro')}</p>
      <nav aria-label={t('rankings.tabs')} className="mt-6 flex flex-wrap gap-x-5">
        {kinds.map((k) => (
          <Link
            key={k}
            href={`/${lang}/rankings?kind=${k}${filterQuery}`}
            aria-current={k === kind ? 'page' : undefined}
            className={`label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline ${k === kind ? 'text-accent underline' : ''}`}
          >
            {t(`rankings.kind.${k}`)}
          </Link>
        ))}
      </nav>
      <p className="mt-2 text-sm text-muted">{t(`rankings.about.${kind}`)}</p>
      {ranking !== null && (ranking.familyOptions.length > 0 || ranking.brandOptions.length > 0 || family || brand) && (
        <form role="search" aria-label={t('rankings.filters')} action={`/${lang}/rankings`} method="get" className="mt-4 flex flex-wrap items-end gap-3" data-testid="rankings-filters">
          <input type="hidden" name="kind" value={kind} />
          <div className="flex flex-col gap-1">
            <label htmlFor="rk-family" className="text-sm font-medium">{t('rankings.family')}</label>
            <select id="rk-family" name="family" defaultValue={family} className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-3 text-base">
              <option value="">{t('rankings.any')}</option>
              {ranking.familyOptions.map((f) => <option key={f} value={f}>{f}</option>)}
            </select>
          </div>
          <div className="flex flex-col gap-1">
            <label htmlFor="rk-brand" className="text-sm font-medium">{t('rankings.brand')}</label>
            <select id="rk-brand" name="brand" defaultValue={brand} className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-3 text-base">
              <option value="">{t('rankings.any')}</option>
              {ranking.brandOptions.map((b) => <option key={b.slug} value={b.slug}>{b.name}</option>)}
            </select>
          </div>
          <Button type="submit" variant="secondary">{t('rankings.apply')}</Button>
        </form>
      )}

      {ranking === null && <p role="status" className="mt-6">{t('rankings.unavailable')}</p>}
      {ranking !== null && !ranking.enoughData && <p role="status" className="mt-6" data-testid="rankings-empty">{t('rankings.notEnough')}</p>}
      {ranking !== null && ranking.enoughData && (
        <ol className="mt-6 space-y-1" data-testid="rankings-list">
          {ranking.items.map((i) => (
            <li key={i.fragranceId} className="flex flex-wrap items-baseline gap-x-4 border-t border-line py-3">
              <span className="w-8 text-muted tabular-nums">{i.rank}</span>
              <Link href={`/${lang}/fragrance/${i.fragranceId}`} className="inline-flex min-h-11 items-center font-medium underline underline-offset-4">{i.name}</Link>
              <span className="text-sm text-muted">{i.house}</span>
              <span className="ml-auto text-sm">
                {kind === 'top' && i.score !== null && `${i.score.toLocaleString(lang)} / 5 · ${t(confidenceKey(i.confidence))}`}
                {kind === 'saved' && (i.savers !== null ? t('rankings.savers', { count: i.savers }) : t('rankings.fewerThanFive'))}
                {kind === 'rising' && t('rankings.trendUp')}
              </span>
            </li>
          ))}
        </ol>
      )}
      {ranking?.updatedAt && <p className="mt-4 text-xs text-muted">{t('rankings.updated', { date: new Date(ranking.updatedAt).toLocaleDateString(lang, { day: 'numeric', month: 'long', year: 'numeric' }) })}</p>}
      {hasNext && <p className="mt-4"><Link href={`/${lang}/rankings?kind=${kind}&page=${pageNumber + 1}${filterQuery}`} className="underline underline-offset-4">{t('rankings.more')}</Link></p>}
      <p className="mt-8"><Link href={`/${lang}/rankings/method`} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('rankings.methodLink')}</Link></p>
    </Container>
  );
}
