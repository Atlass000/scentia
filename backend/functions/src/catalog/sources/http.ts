// Small HTTP helper for source APIs: timeout, polite pacing, bounded retries.

export interface HttpOptions {
  timeoutMs?: number;
  retries?: number;
  /** Minimum gap between two requests to the same host (politeness / rate limits). */
  minIntervalMs?: number;
  /** Called with every response body; used by contract tests to record real answers. */
  record?: (url: string, body: unknown) => void;
  fetchImpl?: typeof fetch;
  sleep?: (ms: number) => Promise<void>;
}

export const USER_AGENT = 'ScentiaBot/1.0 (+https://github.com/Atlass000/scentia; fragrance finder app)';

const lastRequestAt = new Map<string, number>();
const defaultSleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms));

export class HttpError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

async function pace(host: string, minIntervalMs: number, sleep: (ms: number) => Promise<void>) {
  const last = lastRequestAt.get(host) ?? 0;
  const wait = last + minIntervalMs - Date.now();
  if (wait > 0) await sleep(wait);
  lastRequestAt.set(host, Date.now());
}

/** Fetches JSON (or SSE-wrapped JSON) with timeout and retries on 429/5xx/network errors. */
export async function requestJson(url: string, init: RequestInit = {}, opts: HttpOptions = {}): Promise<{ body: unknown; headers: Headers }> {
  const { timeoutMs = 10_000, retries = 2, minIntervalMs = 500, record } = opts;
  const fetchImpl = opts.fetchImpl ?? fetch;
  const sleep = opts.sleep ?? defaultSleep;
  const host = new URL(url).host;

  let attempt = 0;
  for (;;) {
    await pace(host, minIntervalMs, sleep);
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), timeoutMs);
    try {
      const res = await fetchImpl(url, {
        ...init,
        headers: { 'User-Agent': USER_AGENT, Accept: 'application/json', ...(init.headers ?? {}) },
        signal: controller.signal,
      });
      if (res.status === 429 || res.status >= 500) throw new HttpError(res.status, `HTTP ${res.status} from ${host}`);
      const text = await res.text();
      if (!res.ok) throw new HttpError(res.status, `HTTP ${res.status} from ${host}: ${text.slice(0, 200)}`);
      const body = parseBody(text, res.headers.get('content-type') ?? '');
      record?.(url, body);
      return { body, headers: res.headers };
    } catch (err) {
      const retriable = !(err instanceof HttpError) || err.status === 429 || err.status >= 500;
      if (!retriable || attempt >= retries) throw err;
      attempt++;
      await sleep(500 * 2 ** attempt);
    } finally {
      clearTimeout(timer);
    }
  }
}

/** Plain JSON, or a Server-Sent Events stream whose `data:` lines carry JSON (MCP over HTTP). */
export function parseBody(text: string, contentType: string): unknown {
  if (contentType.includes('text/event-stream') || /^(event|data):/m.test(text.trimStart().slice(0, 20))) {
    const payloads = text
      .split('\n')
      .filter((l) => l.startsWith('data:'))
      .map((l) => l.slice(5).trim())
      .filter(Boolean);
    const last = payloads[payloads.length - 1];
    return last ? JSON.parse(last) : null;
  }
  return text ? JSON.parse(text) : null;
}
