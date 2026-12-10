import { cookies, headers } from 'next/headers';
import { defaultLocale, isLocale, localeCookie, matchLocale, type Locale } from './config';
import enMessages from './messages/en.json';
import trMessages from './messages/tr.json';
import { makeT, type Messages } from './translate';

const dictionaries: Record<Locale, Messages> = { en: enMessages, tr: trMessages };

export async function getLocale(): Promise<Locale> {
  const saved = (await cookies()).get(localeCookie)?.value;
  if (isLocale(saved)) return saved;
  const fromBrowser = matchLocale((await headers()).get('accept-language'));
  return fromBrowser ?? defaultLocale;
}

export function getMessages(locale: Locale): Messages {
  return dictionaries[locale];
}

export async function getT() {
  const locale = await getLocale();
  return { locale, t: makeT(dictionaries[locale]) };
}
