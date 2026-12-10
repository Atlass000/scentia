import type { MessageKey, TFunction } from '@/i18n/translate';

export type ApiResult = { ok: boolean; status: number; data: unknown };

// Same-origin calls: Next.js proxies /api/* to the API, so the session cookie stays on this host.
export async function callApi(method: 'GET' | 'POST' | 'PUT' | 'DELETE', path: string, body?: unknown): Promise<ApiResult> {
  const response = await fetch(path, {
    method,
    credentials: 'same-origin',
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  let data: unknown = null;
  try {
    data = await response.json();
  } catch {
    // 204 and other empty answers
  }
  return { ok: response.ok, status: response.status, data };
}

// Known API answers (English titles) mapped to translated text. Unknown text falls back to what the API said.
const knownTitles: Record<string, MessageKey> = {
  'Invalid e-mail or password, or the account is temporarily locked.': 'errors.invalidLogin',
  'The link is invalid or has expired.': 'errors.invalidLink',
  'The current password is not correct.': 'errors.currentPassword',
  'The password is not correct.': 'errors.password',
};

// Turns an RFC 9457 problem (or validation problem) into one readable line. Never shows raw server text as HTML.
export function problemText(result: ApiResult, t: TFunction): string {
  if (result.status === 429) return t('errors.tooMany');
  const data = result.data as { title?: string; errors?: Record<string, string[]> } | null;
  if (data?.errors) return Object.values(data.errors).flat().join(' ');
  const key = data?.title ? knownTitles[data.title] : undefined;
  if (key) return t(key);
  return data?.title ?? t('errors.generic');
}
