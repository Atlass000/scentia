import { redirect } from 'next/navigation';
import { getLocale } from '@/i18n/server';

// Old, language-less address: send visitors to the page in their language.
export default async function FinderRedirect() {
  redirect(`/${await getLocale()}/finder`);
}
