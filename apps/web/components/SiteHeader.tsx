import Link from 'next/link';
import { getT } from '@/i18n/server';
import { LanguageSwitcher } from './LanguageSwitcher';

export async function SiteHeader() {
  const { t, locale } = await getT();
  return (
    <header className="border-b border-line bg-surface-raised">
      <div className="mx-auto flex max-w-4xl flex-wrap items-center justify-between gap-3 px-6 py-3">
        <Link href="/" className="inline-flex min-h-11 items-center text-xl font-semibold tracking-tight">
          Scentia
        </Link>
        <nav aria-label="Main" className="flex flex-wrap items-center gap-x-5 gap-y-1 text-sm">
          <Link href={`/${locale}/finder`} className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('nav.finder')}</Link>
          <Link href={`/${locale}/catalog`} className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('nav.catalog')}</Link>
          <Link href="/pricing" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('nav.pricing')}</Link>
          <Link href="/login" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('nav.signIn')}</Link>
          <Link href="/register" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('nav.register')}</Link>
          <LanguageSwitcher />
        </nav>
      </div>
    </header>
  );
}
