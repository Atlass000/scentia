import Link from 'next/link';
import { CookieSettingsButton } from './CookieConsent';
import { getT } from '@/i18n/server';

export async function SiteFooter() {
  const { t } = await getT();
  return (
    <footer className="border-t border-line bg-surface-raised">
      <div className="mx-auto flex max-w-4xl flex-wrap items-center justify-between gap-3 px-6 py-6 text-sm text-muted">
        <p>{t('footer.copyright', { year: new Date().getFullYear() })}</p>
        <nav aria-label="Legal" className="flex gap-5">
          <Link href="/privacy" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('footer.privacy')}</Link>
          <Link href="/terms" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('footer.terms')}</Link>
          <Link href="/cookies" className="inline-flex min-h-11 items-center underline-offset-4 hover:underline">{t('footer.cookies')}</Link>
          <CookieSettingsButton />
        </nav>
      </div>
    </footer>
  );
}
