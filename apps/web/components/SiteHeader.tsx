import Link from 'next/link';
import { getT } from '@/i18n/server';
import { LanguageSwitcher } from './LanguageSwitcher';

export async function SiteHeader() {
  const { t, locale } = await getT();
  return (
    <header className="border-b border-line bg-surface">
      <div className="mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-3 px-6 py-3">
        <Link href="/" className="inline-flex min-h-11 items-center font-[family-name:var(--font-display)] text-3xl font-medium italic tracking-tight">
          Scentia
        </Link>
        <nav aria-label="Main" className="flex flex-wrap items-center gap-x-5 gap-y-1 text-sm">
          <Link href={`/${locale}/finder`} className="label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline">{t('nav.finder')}</Link>
          <Link href={`/${locale}/catalog`} className="label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline">{t('nav.catalog')}</Link>
          <Link href="/pricing" className="label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline">{t('nav.pricing')}</Link>
          <Link href="/login" className="label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline">{t('nav.signIn')}</Link>
          <Link href="/register" className="label-caps inline-flex min-h-11 items-center underline-offset-8 hover:text-accent hover:underline">{t('nav.register')}</Link>
          <LanguageSwitcher />
        </nav>
      </div>
    </header>
  );
}
