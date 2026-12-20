import type { Locale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import type { OfferDto } from '@/server/catalog';
import Link from 'next/link';

function ago(iso: string, now: number, lang: string) {
  const hours = Math.max(0, Math.round((now - new Date(iso).getTime()) / 3_600_000));
  const rtf = new Intl.RelativeTimeFormat(lang, { numeric: 'auto' });
  return hours < 1 ? rtf.format(0, 'hour') : hours < 48 ? rtf.format(-hours, 'hour') : rtf.format(-Math.round(hours / 24), 'day');
}

// Where to buy. Prices come from shops an admin has added; a price older than 72 hours is not shown (only its link).
export async function OffersBox({ lang, offers, hasSponsored, now }: { lang: Locale; offers: OfferDto[]; hasSponsored: boolean; now: number }) {
  const { t } = await getT();
  if (offers.length === 0) return null;
  const money = new Intl.NumberFormat(lang, { style: 'currency', currency: 'TRY' });
  return (
    <section aria-labelledby="offers" className="mt-8" data-testid="offers">
      <h2 id="offers" className="display-section">{t('offers.title')}</h2>
      <ul className="mt-3 space-y-1">
        {offers.map((o) => (
          <li key={`${o.sellerId}-${o.sizeMl ?? 'x'}-${o.variant ?? ''}`} className="flex flex-wrap items-baseline gap-x-4 border-t border-line py-3">
            <a
              href={o.url}
              rel={o.sponsored ? 'noopener noreferrer sponsored' : 'noopener noreferrer'}
              target="_blank"
              className="inline-flex min-h-11 items-center font-medium underline underline-offset-4"
            >
              {o.seller}
              <span className="sr-only"> ({t('offers.opensSite')})</span>
            </a>
            <span className="text-sm text-muted">{[o.variant, o.sizeMl ? `${o.sizeMl} ml` : null].filter(Boolean).join(' · ')}</span>
            <span className="ml-auto text-right">
              {o.price !== null ? <span className="font-medium tabular-nums">{money.format(o.price)}</span> : <span className="text-sm">{t('offers.notConfirmed')}</span>}
              <span className="block text-xs text-muted">
                {t('offers.checked', { when: ago(o.checkedAt, now, lang) })}
                {o.freshness === 'stale' && ` · ${t('offers.mayHaveChanged')}`}
                {o.inStock === false && ` · ${t('offers.outOfStock')}`}
              </span>
            </span>
            {o.history && (
              <div className="basis-full pb-1 text-xs text-muted" data-testid="price-history">
                {o.history.building || o.history.windows.length === 0 ? (
                  <p>{t('offers.history.building')}</p>
                ) : (
                  o.history.windows.map((w) => (
                    <p key={w.days}>
                      {t('offers.history.lowest', { days: w.days, price: money.format(w.min) })}
                      <br />
                      {t('offers.history.highest', { days: w.days, price: money.format(w.max) })}
                    </p>
                  ))
                )}
              </div>
            )}
          </li>
        ))}
      </ul>
      {hasSponsored && <p className="mt-2 text-sm text-muted">{t('offers.sponsored')}</p>}
      <p className="mt-2 text-xs text-muted">
        {t('offers.disclaimer')} <Link href={`/${lang}/prices`} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('offers.howLink')}</Link>
      </p>
    </section>
  );
}
