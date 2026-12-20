import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { fragranceIdPattern, safeHref, type NoteDto } from '@/client/catalog';
import { AddToCollection } from '@/components/community/AddToCollection';
import { OffersBox } from '@/components/catalog/OffersBox';
import { CommunitySection } from '@/components/community/CommunitySection';
import { FavoriteButton } from '@/components/FavoriteButton';
import { Bottle } from '@/components/scene/Bottle';
import { BottleRing } from '@/components/scene/BottleRing';
import { FlowerPhoto } from '@/components/scene/FlowerPhoto';
import { Drift } from '@/components/scene/Drift';
import { Dahlia } from '@/components/scene/Dahlia';
import { dominantFlower } from '@/components/scene/flowerNote';
import { ButtonLink } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { isLocale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getFragrance, getOffers, getSimilar } from '@/server/catalog';
import { pageMetadata } from '@/server/seo';

type Props = { params: Promise<{ lang: string; id: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang, id } = await params;
  if (!isLocale(lang) || !fragranceIdPattern.test(id)) return {};
  const fragrance = await getFragrance(id, lang);
  if (!fragrance) return {};
  const { t } = await getT();
  return pageMetadata({
    lang,
    path: `/fragrance/${id}`,
    title: `${t('fragrance.metaTitle', { name: fragrance.name, house: fragrance.house })} | Scentia`,
    description: t('fragrance.metaDescription', { name: fragrance.name, house: fragrance.house }),
  });
}

// One dominant colour per scene. The family text comes from the source, so unknown values fall back to night blue.
function sceneClass(family: string | null): string {
  const f = (family ?? '').toLowerCase();
  if (/fresh|citrus|aqua|marine|green/.test(f)) return 'scene-teal';
  if (/floral|flower|gourmand|sweet/.test(f)) return 'scene-violet';
  return 'scene-indigo';
}

function NoteTier({ title, notes }: { title: string; notes: NoteDto[] }) {
  if (notes.length === 0) return null;
  return (
    <div>
      <h3 className="text-sm font-medium text-muted">{title}</h3>
      <ul className="mt-2 flex flex-wrap gap-2">
        {notes.map((n, i) => (
          <li key={`${n.id ?? n.name}-${i}`} className="rounded-control border border-line px-3 py-1 text-sm">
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
  const offerData = await getOffers(id);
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
  const sceneNotes = [...heart, ...base, ...top].map((n) => n.name).filter((n, i, all) => all.indexOf(n) === i).slice(0, 4);
  const flower = dominantFlower(fragrance.notes);
  const ringText = [fragrance.house, fragrance.name, ...sceneNotes.slice(0, 2)].join('. ') + '.';

  // Structured data without price or rating: we hold neither, and nothing is invented for search engines.
  const structured = {
    '@context': 'https://schema.org',
    '@type': 'Product',
    name: fragrance.name,
    brand: { '@type': 'Brand', name: fragrance.house },
    ...(fragrance.description ? { description: fragrance.description } : {}),
  };

  return (
    <>
      {/* A data block, not executable script; "<" is escaped so the text can never close the tag. */}
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(structured).replace(/</g, '\\u003c') }} />
      <article>
        <section className={`${sceneClass(fragrance.family)} relative isolate overflow-hidden`}>
          {!flower && <Drift className="absolute left-1/2 top-[34%] -z-10 w-[190vw] max-w-none -translate-x-1/2 -translate-y-1/2 blur-2xl md:top-1/2 md:w-[min(120vw,1700px)]" />}
          {flower?.photo && <FlowerPhoto slug={flower.photo} className="absolute left-1/2 top-[34%] -z-10 aspect-square w-[min(100vw,80svh)] -translate-x-1/2 -translate-y-1/2 md:top-1/2" />}
          {flower && !flower.photo && <Dahlia kind={flower.kind} className="absolute left-1/2 top-[34%] -z-10 w-[190vw] max-w-none -translate-x-1/2 -translate-y-1/2 md:top-1/2 md:w-[min(120vw,1700px)]" />}
          <div className="mx-auto grid max-w-[1600px] gap-8 px-5 py-10 md:min-h-[min(92svh,860px)] md:grid-cols-[1fr_auto_1fr] md:items-center md:px-[5%] md:py-8">
            <div className="relative order-2 flex w-full max-w-sm flex-col gap-4 md:order-1">
              <p className="label-caps text-muted">{t('fragrance.by', { house: fragrance.house })}</p>
              <h1 className="display-title-md">{fragrance.name}</h1>
              {flower && <p className="label-caps text-accent">{t('fragrance.sceneFlower', { note: flower.name })}</p>}
              {sceneNotes.length > 0 && <p className="text-sm leading-6 text-muted">{t('fragrance.sceneNotes', { notes: sceneNotes.join(', ') })}</p>}
            </div>
            <div className="relative order-1 mx-auto grid h-[86vw] w-[86vw] place-items-center md:order-2 md:h-[min(58vw,72svh)] md:w-[min(58vw,72svh)]">
              <BottleRing text={ringText} className="absolute inset-0 h-full w-full text-ink" />
              <Bottle house={fragrance.house} name={fragrance.name} concentration={fragrance.concentration} className="relative h-[48%] w-auto" />
            </div>
            <div className="relative order-3 flex w-full max-w-sm flex-col gap-4 md:justify-self-end">
              <FavoriteButton fragranceId={fragrance.id} />
              <AddToCollection fragranceId={fragrance.id} />
              <a href="#similar" className="inline-flex min-h-11 items-center text-sm underline underline-offset-4 hover:text-accent">{t('fragrance.toSimilar')}</a>
              <a href="#sources" className="inline-flex min-h-11 items-center text-sm underline underline-offset-4 hover:text-accent">{t('fragrance.toSources')}</a>
            </div>
          </div>
        </section>
        <Container>

        {facts.length > 0 && (
          <section aria-labelledby="details" className="mt-8">
            <h2 id="details" className="display-section">{t('fragrance.details')}</h2>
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
          <h2 id="notes" className="display-section">{t('finder.notesHeading')}</h2>
          <NoteTier title={t('fragrance.top')} notes={top} />
          <NoteTier title={t('fragrance.heart')} notes={heart} />
          <NoteTier title={t('fragrance.base')} notes={base} />
          <NoteTier title={t('fragrance.other')} notes={other} />
        </section>

        {fragrance.accords.length > 0 && (
          <section aria-labelledby="accords" className="mt-8">
            <h2 id="accords" className="display-section">{t('fragrance.accords')}</h2>
            <ul className="mt-3 flex flex-wrap gap-2">
              {fragrance.accords.map((a) => (
                <li key={a.name} className="rounded-control border border-line px-3 py-1 text-sm">{a.name}</li>
              ))}
            </ul>
          </section>
        )}

        {fragrance.description && (
          <section aria-labelledby="about" className="mt-8">
            <h2 id="about" className="display-section">{t('fragrance.about')}</h2>
            <p className="mt-3 max-w-prose whitespace-pre-line">{fragrance.description}</p>
          </section>
        )}

        <OffersBox lang={lang} offers={offerData.offers} hasSponsored={offerData.hasSponsored} now={offerData.now} />

        <CommunitySection fragranceId={fragrance.id} />

        <section aria-labelledby="sources" className="mt-8 border-t border-line pt-6">
          <h2 id="sources" className="display-section">{t('fragrance.sources')}</h2>
          {fragrance.photo && fragrance.photo.url.startsWith('/api/v1/fragrances/') && (
            // Our own copy, same origin (img-src 'self'). Plain <img>: next/image adds an inline style, which the CSP forbids.
            // eslint-disable-next-line @next/next/no-img-element
            <img
              src={fragrance.photo.url}
              alt={t('fragrance.photoAlt', { name: fragrance.name, house: fragrance.house })}
              width={480}
              height={480}
              loading="lazy"
              decoding="async"
              data-testid="fragrance-photo"
              className="mt-3 h-auto max-h-[480px] w-full max-w-md rounded-control border border-line object-contain"
            />
          )}
          {fragrance.photo && (
            <p className="mt-3 text-sm" data-testid="photo-credit">
              {safeHref(fragrance.photo.sourceUrl) ? (
                <a href={safeHref(fragrance.photo.sourceUrl) as string} rel="noopener noreferrer nofollow" target="_blank" className="underline underline-offset-4">
                  {t('fragrance.photoCredit', { author: fragrance.photo.author, licence: fragrance.photo.licence })}
                </a>
              ) : (
                t('fragrance.photoCredit', { author: fragrance.photo.author, licence: fragrance.photo.licence })
              )}
            </p>
          )}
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
            <h2 id="similar" className="display-section">{t('fragrance.similar')}</h2>
            <p className="mt-1 text-sm text-muted">{t('fragrance.similarIntro')}</p>
            <ul className="mt-3 grid gap-3 sm:grid-cols-2">
              {similar.map((s) => (
                <li key={s.fragrance.id} className="border-t border-line py-4">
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
        </Container>
      </article>
    </>
  );
}
