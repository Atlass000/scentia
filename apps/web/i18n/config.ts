// One entry per language. Adding a language = a dictionary file in ./messages plus one line here.
// `dir` makes right-to-left languages (Arabic, Hebrew, Persian...) work: the root <html> gets it.
export const locales = {
  en: { label: 'English', dir: 'ltr' },
  tr: { label: 'Türkçe', dir: 'ltr' },
} as const;

export type Locale = keyof typeof locales;
export const defaultLocale: Locale = 'en';
export const localeCookie = 'scentia-locale';

export function isLocale(value: string | null | undefined): value is Locale {
  return value !== undefined && value !== null && Object.prototype.hasOwnProperty.call(locales, value);
}

// Picks the best supported language from an Accept-Language header ("tr-TR,tr;q=0.9,en;q=0.8"), else English.
export function matchLocale(acceptLanguage: string | null | undefined): Locale {
  if (!acceptLanguage) return defaultLocale;
  const wanted = acceptLanguage
    .split(',')
    .map((part) => {
      const [tag = '', q] = part.trim().split(';q=');
      return { base: tag.toLowerCase().split('-')[0] ?? '', q: q === undefined ? 1 : Number.parseFloat(q) || 0 };
    })
    .filter((item) => item.base.length > 0)
    .sort((a, b) => b.q - a.q);
  for (const item of wanted) {
    if (isLocale(item.base)) return item.base;
  }
  return defaultLocale;
}
