'use client';

import { createContext, useContext, type ReactNode } from 'react';

// The Turnstile site key is public by design, but it is read on the server at run time (not baked into the build).
const SiteKeyContext = createContext<string | null>(null);

export function HumanCheckProvider({ siteKey, children }: { siteKey: string | null; children: ReactNode }) {
  return <SiteKeyContext.Provider value={siteKey}>{children}</SiteKeyContext.Provider>;
}

export function useSiteKey(): string | null {
  return useContext(SiteKeyContext);
}
