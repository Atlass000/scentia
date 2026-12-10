import { notFound, redirect } from 'next/navigation';
import { fragranceIdPattern } from '@/client/catalog';
import { getLocale } from '@/i18n/server';

export default async function FragranceRedirect({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  if (!fragranceIdPattern.test(slug)) notFound();
  redirect(`/${await getLocale()}/fragrance/${slug}`);
}
