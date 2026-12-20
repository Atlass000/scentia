import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { ReportButton } from '@/components/community/ReportButton';
import { Container } from '@/components/ui/Container';
import { isLocale } from '@/i18n/config';
import { getT } from '@/i18n/server';
import { getPublicCollection } from '@/server/catalog';
import { pageMetadata } from '@/server/seo';

type Props = { params: Promise<{ lang: string; id: string }> };

const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// Public collections stay out of search engines until the owner has looked at what people share.
export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang, id } = await params;
  if (!isLocale(lang) || !guid.test(id)) return {};
  const collection = await getPublicCollection(id);
  if (!collection) return {};
  return pageMetadata({ lang, path: `/collections/${id}`, title: `${collection.name} | Scentia`, noindex: true, alternates: false });
}

export default async function CollectionPage({ params }: Props) {
  const { lang, id } = await params;
  if (!isLocale(lang) || !guid.test(id)) notFound();
  const collection = await getPublicCollection(id);
  if (!collection) notFound();
  const { t } = await getT();

  return (
    <Container narrow>
      <p className="label-caps text-muted">{t('collections.by', { owner: collection.owner })}</p>
      <h1 className="display-page mt-2">{collection.name}</h1>
      {collection.description && <p className="mt-3 max-w-prose text-muted">{collection.description}</p>}
      {collection.items.length === 0 && <p className="mt-6">{t('collections.empty')}</p>}
      <ul className="mt-6 space-y-1">
        {collection.items.map((i) => (
          <li key={i.id} className="border-t border-line py-3">
            <Link href={`/${lang}/fragrance/${i.id}`} className="inline-flex min-h-11 items-center font-medium underline underline-offset-4">{i.name}</Link>
            <span className="ml-3 text-sm text-muted">{i.house}</span>
          </li>
        ))}
      </ul>
      <div className="mt-6"><ReportButton targetType="collection" targetId={collection.id} /></div>
    </Container>
  );
}
