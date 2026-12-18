import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { fragranceIdPattern, safeHref, type NoteDto } from '@/client/catalog';
import { FavoriteButton } from '@/components/FavoriteButton';
import { ButtonLink } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { isLocale, locales } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getFragrance, getSimilar } from '@/server/catalog';

type Props = { params: Promise<{ lang: string; id: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang, id } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(id)) return {};
  const fragrance = await getFragrance(id, lang);
  if (!fragrance) return {};
  const { t } = await getT();
  return {
    title: `${t('fragrance.metaTitle', { name: fragrance.name, house: fragrance.house })} | Scentia`,
    description: t('fragrance.metaDescription', { name: fragrance.name, house: fragrance.house }),
    openGraph: {
      type: 'website',
      title: t('fragrance.metaTitle', { name: fragrance.name, house: fragrance.house }),
      description: t('fragrance.metaDescription', { name: fragrance.name, house: fragrance.house }),
      url: `/${lang}/fragrance/${id}`,
      siteName: 'Scentia',
    },
    alternates: {
      canonical: `/${lang}/fragrance/${id}`,
      languages: Object.fromEntries(Object.keys(locales).map((l) => [l, `/${l}/fragrance/${id}`])),
    },
  };
}

function NoteTier({ title, notes }: { title: string; notes: NoteDto[] }) {
  if (notes.length === 0) return null;
  return (
    <div>
      <h3 className="text-sm font-medium text-muted">{title}</h3>
      <ul className="mt-2 flex flex-wrap gap-2">
        {notes.map((n, i) => (
          <li key={`${n.id ?? n.name}-${i}`} className="rounded-control border border-line bg-surface-raised px-3 py-1 text-sm">
            {n.name}
          </li>
        ))}
      </ul>
    </div>
  );
}

export default async function FragrancePage({ params }: Props) {
  const { lang, id } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(id)) notFound();
  const fragrance = await getFragrance(id, lang);
  if (!fragrance) notFound();
  const { t } = await getT();
  const similar = await getSimilar(id, lang);
  const noteName = new Map(
    [...fragrance.notes.top, ...fragrance.notes.heart, ...fragrance.notes.base, ...fragrance.notes.other].filter((n) => n.id).map((n) => [n.id as string, n.name]),
  );

  const facts: [string, string][] = [];
  if (fragrance.year) facts.push([t('fragrance.year'), String(fragrance.year)]);
  if (fragrance.concentration) facts.push([t('fragrance.concentration'), fragrance.concentration]);
  if (fragrance.gender) facts.push([t('fragrance.gender'), t(`gender.${fragrance.gender}`)]);
  if (fragrance.category) facts.push([t('fragrance.category'), t(`category.${fragrance.category}`)]);
  if (fragrance.family) facts.push([t('fragrance.family'), fragrance.family]);
  if (fragrance.perfumers.length) facts.push([t('fragrance.perfumers'), fragrance.perfumers.join(', ')]);
  const { top, heart, base, other } = fragrance.notes;

  // Structured data without price or rating: we hold neither, and nothing is invented for search engines.
  const structured = {
    '@context': 'https://schema.org',
    '@type': 'Product',
    name: fragrance.name,
    brand: { '@type': 'Brand', name: fragrance.house },
    ...(fragrance.description ? { description: fragrance.description } : {}),
  };

  return (
    <Container>
      {/* A data block, not executable script; "<" is escaped so the text can never close the tag. */}
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(structured).replace(/</g, '\\u003c') }} />
      <article>
        <h1 className="text-3xl font-semibold tracking-tight">{fragrance.name}</h1>
        <p className="mt-1 text-lg text-muted">{t('fragrance.by', { house: fragrance.house })}</p>
        <div className="mt-4"><FavoriteButton fragranceId={fragrance.id} /></div>

        {facts.length > 0 && (
          <section aria-labelledby="details" className="mt-8">
            <h2 id="details" className="text-xl font-semibold">{t('fragrance.details')}</h2>
            <dl className="mt-3 grid grid-cols-[max-content_1fr] gap-x-6 gap-y-1 text-sm">
              {facts.map(([label, value]) => (
                <div key={label} className="contents">
                  <dt className="text-muted">{label}</dt>
                  <dd>{value}</dd>
                </div>
              ))}
            </dl>
          </section>
        )}

        <section aria-labelledby="notes" className="mt-8 space-y-4">
          <h2 id="notes" className="text-xl font-semibold">{t('finder.notesHeading')}</h2>
          <NoteTier title={t('fragrance.top')} notes={top} />
          <NoteTier title={t('fragrance.heart')} notes={heart} />
          <NoteTier title={t('fragrance.base')} notes={base} />
          <NoteTier title={t('fragrance.other')} notes={other} />
        </section>

        {fragrance.accords.length > 0 && (
          <section aria-labelledby="accords" className="mt-8">
            <h2 id="accords" className="text-xl font-semibold">{t('fragrance.accords')}</h2>
            <ul className="mt-3 flex flex-wrap gap-2">
              {fragrance.accords.map((a) => (
                <li key={a.name} className="rounded-control border border-line bg-surface-raised px-3 py-1 text-sm">{a.name}</li>
              ))}
            </ul>
          </section>
        )}

        {fragrance.description && (
          <section aria-labelledby="about" className="mt-8">
            <h2 id="about" className="text-xl font-semibold">{t('fragrance.about')}</h2>
            <p className="mt-3 max-w-prose whitespace-pre-line">{fragrance.description}</p>
          </section>
        )}

        <section aria-labelledby="sources" className="mt-8 border-t border-line pt-6">
          <h2 id="sources" className="text-xl font-semibold">{t('fragrance.sources')}</h2>
          <ul className="mt-3 space-y-2 text-sm">
            {fragrance.sources.map((s) => {
              const href = safeHref(s.url);
              return (
                <li key={`${s.source}-${s.url ?? s.attribution}`}>
                  {s.attribution}
                  {href && (
                    <>
                      {' · '}
                      <a href={href} rel="noopener noreferrer nofollow" target="_blank" className="underline underline-offset-4">
                        {t('fragrance.sourceLink')}
                      </a>
                    </>
                  )}
                </li>
              );
            })}
          </ul>
        </section>

        {similar.length > 0 && (
          <section aria-labelledby="similar" className="mt-8">
            <h2 id="similar" className="text-xl font-semibold">{t('fragrance.similar')}</h2>
            <p className="mt-1 text-sm text-muted">{t('fragrance.similarIntro')}</p>
            <ul className="mt-3 grid gap-3 sm:grid-cols-2">
              {similar.map((s) => (
                <li key={s.fragrance.id} className="rounded-control border border-line bg-surface-raised p-4">
                  <a href={`/${lang}/fragrance/${s.fragrance.id}`} className="font-medium underline underline-offset-4">{s.fragrance.name}</a>
                  <p className="text-sm text-muted">{s.fragrance.house}</p>
                  {s.sharedNoteIds.length > 0 && (
                    <p className="mt-1 text-sm">
                      {t('fragrance.similarShared', { notes: s.sharedNoteIds.map((n) => noteName.get(n) ?? n).join(', ') })}
                    </p>
                  )}
                </li>
              ))}
            </ul>
          </section>
        )}

        <ButtonLink href={`/${lang}/finder`} variant="secondary" className="mt-10">{t('fragrance.back')}</ButtonLink>
      </article>
    </Container>
  );
}
