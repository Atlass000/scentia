// Cookie choice, kept in one first-party cookie (it records the choice itself, so it is strictly necessary).
// Today Scentia sets only essential cookies; anything optional (e.g. analytics) must call hasConsent() first.
export type ConsentChoice = 'all' | 'essential';

const NAME = 'scentia-consent';
const SIX_MONTHS = 60 * 60 * 24 * 183;
export const REOPEN_EVENT = 'scentia:cookie-settings';

export function readConsent(): ConsentChoice | null {
  const match = document.cookie.split('; ').find((c) => c.startsWith(`${NAME}=`));
  const value = match?.slice(NAME.length + 1);
  return value === 'all' || value === 'essential' ? value : null;
}

export function saveConsent(choice: ConsentChoice): void {
  const secure = window.location.protocol === 'https:' ? '; Secure' : '';
  document.cookie = `${NAME}=${choice}; Max-Age=${SIX_MONTHS}; Path=/; SameSite=Lax${secure}`;
}

export function hasConsent(category: 'optional'): boolean {
  return category === 'optional' && readConsent() === 'all';
}
