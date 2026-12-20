import type { Metadata } from 'next';
import localFont from 'next/font/local';
import './globals.css';
import { CookieConsent } from '@/components/CookieConsent';
import { SiteFooter } from '@/components/SiteFooter';
import { SiteHeader } from '@/components/SiteHeader';
import { locales } from '@/i18n/config';
import { I18nProvider } from '@/i18n/client';
import { getLocale, getMessages, getT } from '@/i18n/server';

// Self-hosted Bodoni Moda 400, upright and true italic (OFL, see app/fonts/OFL.txt). The Latin faces are preloaded; the Latin
// Extended faces (Turkish letters such as Ş ğ İ ı) are only fetched when a glyph is missing from the first.
const display = localFont({
  src: [
    { path: './fonts/bodoni-latin.woff2', weight: '400', style: 'normal' },
    { path: './fonts/bodoni-latin-italic.woff2', weight: '400', style: 'italic' },
  ],
  variable: '--font-bodoni',
  display: 'swap',
  fallback: ['Didot', 'Georgia', 'serif'],
});
const displayExt = localFont({
  src: [
    { path: './fonts/bodoni-latin-ext.woff2', weight: '400', style: 'normal' },
    { path: './fonts/bodoni-latin-ext-italic.woff2', weight: '400', style: 'italic' },
  ],
  variable: '--font-bodoni-ext',
  display: 'swap',
  preload: false,
});

// Defaults for pages that set no tags of their own (sign-in, account, admin); public pages build theirs with server/seo.ts.
export async function generateMetadata(): Promise<Metadata> {
  const { t } = await getT();
  return {
    metadataBase: new URL(process.env.SITE_URL ?? 'http://localhost:3000'),
    title: 'Scentia',
    description: t('meta.default'),
    openGraph: { type: 'website', siteName: 'Scentia', title: 'Scentia', description: t('meta.default'), images: [{ url: '/og.png', width: 1200, height: 630, alt: 'Scentia' }] },
    twitter: { card: 'summary_large_image', title: 'Scentia', description: t('meta.default'), images: ['/og.png'] },
  };
}

export default async function RootLayout({ children }: { children: React.ReactNode }) {
  const locale = await getLocale();
  const messages = getMessages(locale);
  return (
    <html lang={locale} dir={locales[locale].dir} className={`${display.variable} ${displayExt.variable}`}>
      <body className="flex min-h-screen flex-col bg-surface text-ink antialiased">
        <I18nProvider locale={locale} messages={messages}>
          <a
            href="#content"
            className="absolute -top-24 inline-flex min-h-11 items-center focus:top-2 focus:start-2 focus:z-10 focus:rounded-control focus:bg-brand focus:px-4 focus:py-2 focus:text-brand-fg"
          >
            {messages.skip}
          </a>
          <SiteHeader />
          <main id="content" className="flex-1">
            {children}
          </main>
          <SiteFooter />
          <CookieConsent />
        </I18nProvider>
      </body>
    </html>
  );
}
