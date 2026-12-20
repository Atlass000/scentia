import Link from 'next/link';
import type { CatalogPage } from '@/client/browse';
import type { Locale } from '@/i18n/config';
import { getT } from '@/i18n/server';

/** Below this many results the list shows a short invitation line instead of looking unfinished. */
const SMALL_CATALOG = 20;

/** Server-rendered list of catalog results with plain links for paging, so it works without JavaScript. */
export async function CatalogList({ data, lang, pageHref }: { data: CatalogPage; lang: Locale; pageHref: (page: number) => string }) {
  const { t } = await getT();
  const pages = Math.max(1, Math.ceil(data.total / data.pageSize));
  if (data.items.length === 0) return <p className="mt-4 text-sm">{t('catalog.none')}</p>;
  return (
    <>
      <p className="mt-4 text-sm text-muted">{t('catalog.count', { total: data.total })}</p>
      {data.total < SMALL_CATALOG && <p className="mt-1 text-sm">{t('catalog.small')}</p>}
      <ul className="mt-3 grid gap-3 sm:grid-cols-2">
        {data.items.map((f) => (
          <li key={f.id} className="border-t border-line py-4">
            <Link href={`/${lang}/fragrance/${f.id}`} className="inline-flex min-h-11 items-center font-medium underline-offset-4 hover:underline">{f.name}</Link>
            <p className="text-sm text-muted">
              <Link href={`/${lang}/brands/${f.brandSlug}`} className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{f.brand}</Link>
              {f.year ? ` · ${f.year}` : ''}
            </p>
            {!f.reviewed && <p className="mt-1 text-xs text-muted">{t('catalog.unreviewed')}</p>}
          </li>
        ))}
      </ul>
      <nav aria-label={t('catalog.paging')} className="mt-4 flex items-center gap-4 text-sm">
        {data.page > 1 && <Link rel="prev" href={pageHref(data.page - 1)} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('admin.prev')}</Link>}
        <span>{t('admin.page', { page: data.page, pages, total: data.total })}</span>
        {data.page < pages && <Link rel="next" href={pageHref(data.page + 1)} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('admin.next')}</Link>}
      </nav>
    </>
  );
}
