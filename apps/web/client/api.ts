export type ApiResult = { ok: boolean; status: number; data: unknown };

// Same-origin calls: Next.js proxies /api/* to the API, so the session cookie stays on this host.
export async function callApi(method: 'GET' | 'POST' | 'DELETE', path: string, body?: unknown): Promise<ApiResult> {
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

// Turns an RFC 9457 problem (or validation problem) into one readable line. Never shows raw server text as HTML.
export function problemText(result: ApiResult): string {
  if (result.status === 429) return 'Too many attempts. Please wait a minute and try again.';
  const data = result.data as { title?: string; errors?: Record<string, string[]> } | null;
  if (data?.errors) return Object.values(data.errors).flat().join(' ');
  return data?.title ?? 'Something went wrong. Please try again.';
}
