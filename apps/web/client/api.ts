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

// Same as callApi, for a multipart form (file upload). The browser sets the Content-Type with its boundary.
export async function callApiForm(path: string, form: FormData): Promise<ApiResult> {
  const response = await fetch(path, { method: 'POST', credentials: 'same-origin', body: form });
  let data: unknown = null;
  try {
    data = await response.json();
  } catch {
    // empty answers
  }
  return { ok: response.ok, status: response.status, data };
}

// Known API answers (English titles) mapped to translated text. Unknown text falls back to what the API said.
const knownTitles: Record<string, MessageKey> = {
  'Invalid e-mail or password, or the account is temporarily locked.': 'errors.invalidLogin',
  'The link is invalid or has expired.': 'errors.invalidLink',
  'The current password is not correct.': 'errors.currentPassword',
  'The password is not correct.': 'errors.password',
  'You already reported this.': 'community.report.already',
  "A nickname can be changed once a month.": 'errors.community.nicknameSoon',
  "That nickname is taken.": 'errors.community.nicknameTaken',
  "Use 3 to 24 letters, digits, dots, dashes or underscores, with at least one letter.": 'errors.community.nicknameInvalid',
  "Choose a nickname first.": 'errors.community.needNickname',
  "Rate the fragrance first.": 'errors.community.needRating',
  "New accounts can write reviews after 24 hours.": 'errors.community.reviewTooNew',
  "You wrote enough new reviews for today.": 'errors.community.reviewDaily',
  "A moderator hid this review. You can delete it.": 'errors.community.reviewHidden',
  "A review needs at least 20 characters.": 'errors.community.reviewShort',
  "A review can have at most 1500 characters.": 'errors.community.reviewLong',
  "Reviews are plain text: no < or > characters.": 'errors.community.reviewMarkup',
  "Links and addresses are not allowed in reviews.": 'errors.community.reviewLink',
  "This text cannot be published.": 'errors.community.reviewBlocked',
  "Unknown tag.": 'errors.community.reviewTag',
  "A name needs 2 to 60 plain characters, without links.": 'errors.community.collName',
  "A description has at most 300 plain characters, without links.": 'errors.community.collDescription',
  "You reached the number of collections your plan allows.": 'errors.community.collLimit',
  "Choose a nickname before sharing a collection.": 'errors.community.collNickname',
  "New accounts can share collections after 24 hours.": 'errors.community.collTooNew',
  "A moderator hid this collection. You can delete it.": 'errors.community.collHidden',
  "A collection holds at most 100 fragrances.": 'errors.community.collFull',
  "You cannot report your own review.": 'errors.community.reportOwn',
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
