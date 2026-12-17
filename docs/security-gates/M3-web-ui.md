# Security gate report: M3 web interface

Date: 2026-12-10. Scope: everything M3 added to `apps/web`: per-request CSP with nonce (`proxy.ts`), i18n layer (locale cookie,
`Accept-Language`), UI kit, new pages (finder and fragrance shells, legal pages, error pages), Playwright and axe checks in CI.
Method: `SECURITY_GATE.md`. Attacks run only against a local production build with fake data; each is an automated test in
`apps/web/e2e/red-team.spec.ts` and `security-and-i18n.spec.ts`.

Honest limit: written and run by the same team that built it; an independent test is planned for M7.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| M2-open | Medium | CSP allowed inline scripts (carried over from the M2 gate) | **Fixed.** Scripts need the request's nonce; `'unsafe-inline'` and `'unsafe-eval'` are gone from `script-src` (dev mode keeps `unsafe-eval` for hot reload only). The nonce differs on every request (tested). |
| RT-W-info | Info | `style-src` still contains `'unsafe-inline'` (React `style` attributes and framework styles) | Accepted. Style injection is far less dangerous than script injection and no user content is rendered yet. Revisit in M4 when user content appears. |
| RT-W-info2 | Info | The header always shows "Sign in / Create account", even when signed in (it does not know the session) | Accepted, cosmetic. Session-aware header comes with M4. |

No Critical, High or Medium findings remain open.

Attacks tried and held:

- RT-W1: a parser-inserted script without the nonce is refused by the browser (CSP) and does not run.
- RT-W2: markup in a URL segment (`/fragrance/<payload>`) is shown as text; no element is created, no script runs.
- RT-W3: a forged language cookie (`"><script>...`) is ignored: only languages from our own list are accepted, the page stays English.
- RT-W4: a very long `Accept-Language` is handled (300 entries parsed, 60 KB refused by the server with 431), never a 500.
- RT-W5: framing, MIME sniffing, referrer and HSTS headers are present; no `X-Powered-By`.
- RT-W6: pages load nothing from other origins (no fonts, scripts, images or trackers).

Also verified: no violations of WCAG 2.0/2.1/2.2 A and AA found by axe on all 12 public pages in both languages; colour
contrast of all token pairs passes; skip link and keyboard focus work; `npm audit` reports 0 vulnerabilities for the web app.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| `style-src 'unsafe-inline'` | Info | M4 |
| Header not session-aware | Info | M4 |
| Whole dictionary is sent to the browser (small today) | Info | when more languages are added (split per page) |
| Automated checks cover rule-based accessibility only; a manual screen-reader pass is still to do | Info | before launch (M5) |

## Result

Gate passed for M3. The Medium item carried over from M2 (CSP) is closed.

## Update 2026-12-17: style-src hardened
`style-src` is now `'self' 'nonce-…'` (production); `'unsafe-inline'` remains in development mode only. The code has no inline style attributes. `e2e/csp-violations.spec.ts` opens ten pages with a violation listener (and a check that the policy has no `unsafe-inline`); axe tests still pass. Closes RT-W-info.
