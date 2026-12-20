import Link from 'next/link';
import { getT } from '@/i18n/server';
import { LanguageSwitcher } from './LanguageSwitcher';

export async function SiteHeader() {
  const { t, locale } = await getT();
  return (
    <header className="border-b border-line bg-surface">
      <div className="mx-auto flex max-w-[1600px] flex-wrap items-center justify-between gap-x-3 gap-y-0 px-5 py-2 md:px-[5%] md:py-3">
        <Link href="/" className="inline-flex min-h-11 items-center font-[family-name:var(--font-display)] text-3xl font-medium italic tracking-tight">
          Scentia
        </Link>
        <nav aria-label="Main" className="order-3 flex w-full flex-wrap items-center gap-x-3 gap-y-0 max-md:[&_a]:text-xs max-md:[&_a]:tracking-[0.06em] md:order-2 md:w-auto md:gap-x-5">
          <Link href={`/${locale}/finder`} className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.finder')}</Link>
          <Link href={`/${locale}/catalog`} className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.catalog')}</Link>
          <Link href={`/${locale}/rankings`} className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.rankings')}</Link>
          <Link href="/pricing" className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.pricing')}</Link>
          <Link href="/login" className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.signIn')}</Link>
          <Link href="/register" className="label-caps inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-8 hover:text-accent hover:underline">{t('nav.register')}</Link>
        </nav>
        <div className="order-2 md:order-3">
          <LanguageSwitcher />
        </div>
      </div>
    </header>
  );
}
