import { NextResponse, type NextRequest } from 'next/server';
import { isLocale } from '@/i18n/config';

// Per-request Content-Security-Policy with a nonce (ASVS V3): only scripts we ship, or that carry this request's
// nonce, run. No 'unsafe-inline' for scripts. Next.js reads the nonce from this header and stamps its own scripts.
export function proxy(request: NextRequest) {
  const nonce = Buffer.from(crypto.randomUUID()).toString('base64');
  const dev = process.env.NODE_ENV === 'development';
  // The sign-up page embeds Cloudflare Turnstile (bot check); nothing else may talk to or frame that host.
  const last = request.nextUrl.pathname.split('/').filter(Boolean).pop();
  const turnstile = last === 'register';
  const csp = [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' 'strict-dynamic'${dev ? " 'unsafe-eval'" : ''}`,
    // Styles are our own stylesheet files; inline style attributes and style tags are blocked (the nonce lets Next.js's own tags through).
    `style-src 'self' 'nonce-${nonce}'${dev ? " 'unsafe-inline'" : ''}`,
    "img-src 'self' data:",
    "font-src 'self'",
    `connect-src 'self'${turnstile ? ' https://challenges.cloudflare.com' : ''}`,
    ...(turnstile ? ["frame-src https://challenges.cloudflare.com"] : []),
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
  ].join('; ');

  const requestHeaders = new Headers(request.headers);
  requestHeaders.set('x-nonce', nonce);
  // The language in the address (/tr/finder) wins over cookie and browser; a header sent by a client is never trusted.
  requestHeaders.delete('x-locale');
  const first = request.nextUrl.pathname.split('/')[1];
  if (isLocale(first)) requestHeaders.set('x-locale', first);
  requestHeaders.set('Content-Security-Policy', csp);

  const response = NextResponse.next({ request: { headers: requestHeaders } });
  response.headers.set('Content-Security-Policy', csp);
  return response;
}

export const config = {
  matcher: [
    // Prefetches are included on purpose: the page language comes from the address, so they need it too.
    { source: '/((?!_next/static|_next/image|favicon.ico).*)' },
  ],
};
