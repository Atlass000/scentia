'use client';

import Link from 'next/link';
import { useEffect, useState, useSyncExternalStore } from 'react';
import { REOPEN_EVENT, readConsent, saveConsent, type ConsentChoice } from '@/client/consent';
import { useT } from '@/i18n/client';
import { Button } from './ui/Button';

const listeners = new Set<() => void>();
const subscribe = (fn: () => void) => {
  listeners.add(fn);
  return () => listeners.delete(fn);
};
// Server render and first paint assume a choice exists, so the banner never flashes for returning visitors.
const serverSnapshot = () => 'all' as ConsentChoice | null;

export function CookieConsent() {
  const t = useT();
  const stored = useSyncExternalStore(subscribe, readConsent, serverSnapshot);
  const [reopened, setReopened] = useState(false);
  const open = stored === null || reopened;

  useEffect(() => {
    const reopen = () => setReopened(true);
    window.addEventListener(REOPEN_EVENT, reopen);
    return () => window.removeEventListener(REOPEN_EVENT, reopen);
  }, []);

  function choose(choice: ConsentChoice) {
    saveConsent(choice);
    setReopened(false);
    listeners.forEach((fn) => fn());
  }

  if (!open) return null;
  return (
    <section
      aria-labelledby="cookie-h"
      className="fixed inset-x-0 bottom-0 z-20 border-t border-line-strong bg-surface-raised p-4 shadow-lg"
    >
      <div className="mx-auto flex max-w-4xl flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div className="text-sm">
          <h2 id="cookie-h" className="font-semibold">{t('cookieBanner.title')}</h2>
          <p className="mt-1 text-muted">
            {t('cookieBanner.text')} <Link href="/cookies" className="underline">{t('footer.cookies')}</Link>
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button type="button" variant="secondary" onClick={() => choose('essential')}>{t('cookieBanner.reject')}</Button>
          <Button type="button" onClick={() => choose('all')}>{t('cookieBanner.accept')}</Button>
        </div>
      </div>
    </section>
  );
}

export function CookieSettingsButton() {
  const t = useT();
  return (
    <button
      type="button"
      className="py-2 underline-offset-4 hover:underline"
      onClick={() => window.dispatchEvent(new Event(REOPEN_EVENT))}
    >
      {t('cookieBanner.settings')}
    </button>
  );
}
