'use client';

import { usePathname, useRouter } from 'next/navigation';
import { useId } from 'react';
import { isLocale, localeCookie, locales, type Locale } from '@/i18n/config';
import { useI18n } from '@/i18n/client';

export function LanguageSwitcher() {
  const { locale, t } = useI18n();
  const router = useRouter();
  const pathname = usePathname();
  const id = useId();

  function change(next: Locale) {
    // First-party preference cookie, no personal data.
    document.cookie = `${localeCookie}=${next}; Path=/; Max-Age=31536000; SameSite=Lax`;
    const [, first, ...rest] = pathname.split('/');
    if (isLocale(first)) {
      // Language-prefixed page: the address carries the language, so go to the same page in the new one.
      router.push(`/${next}/${rest.join('/')}`);
    } else {
      router.refresh();
    }
  }

  return (
    <div className="flex items-center gap-2 text-sm">
      <label htmlFor={id} className="text-muted">
        {t('lang.label')}
      </label>
      <select
        id={id}
        value={locale}
        onChange={(event) => change(event.target.value as Locale)}
        className="min-h-11 rounded-control border border-line-strong bg-surface-raised px-2 text-ink"
      >
        {(Object.keys(locales) as Locale[]).map((code) => (
          <option key={code} value={code} lang={code}>
            {locales[code].label}
          </option>
        ))}
      </select>
    </div>
  );
}
