import type { Metadata } from 'next';
import '@fontsource-variable/cormorant-garamond/wght.css';
import '@fontsource-variable/cormorant-garamond/wght-italic.css';
import './globals.css';
import { CookieConsent } from '@/components/CookieConsent';
import { SiteFooter } from '@/components/SiteFooter';
import { SiteHeader } from '@/components/SiteHeader';
import { locales } from '@/i18n/config';
import { I18nProvider } from '@/i18n/client';
import { getLocale, getMessages } from '@/i18n/server';

export const metadata: Metadata = {
  metadataBase: new URL(process.env.SITE_URL ?? 'http://localhost:3000'),
  title: 'Scentia',
  description: 'Find perfumes by the notes you love.',
};

export default async function RootLayout({ children }: { children: React.ReactNode }) {
  const locale = await getLocale();
  const messages = getMessages(locale);
  return (
    <html lang={locale} dir={locales[locale].dir}>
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
