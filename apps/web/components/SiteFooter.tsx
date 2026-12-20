import Link from 'next/link';
import { CookieSettingsButton } from './CookieConsent';
import { PilotBanner } from './PilotBanner';
import { getT } from '@/i18n/server';

export async function SiteFooter() {
  const { t } = await getT();
  return (
    <footer className="border-t border-line bg-surface">
      <div className="mx-auto flex w-full max-w-5xl flex-wrap items-center justify-between gap-3 px-5 py-6 md:px-[5%] text-sm text-muted">
        <PilotBanner />
        <p>{t('footer.copyright', { year: new Date().getFullYear() })}</p>
        <nav aria-label="Legal" className="flex gap-5">
          <Link href="/privacy" className="inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-4 hover:text-accent hover:underline">{t('footer.privacy')}</Link>
          <Link href="/terms" className="inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-4 hover:text-accent hover:underline">{t('footer.terms')}</Link>
          <Link href="/cookies" className="inline-flex min-h-11 min-w-11 items-center justify-center underline-offset-4 hover:text-accent hover:underline">{t('footer.cookies')}</Link>
          <CookieSettingsButton />
        </nav>
      </div>
    </footer>
  );
}
