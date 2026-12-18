# F3 gate report: visitor monthly allowance (ADR-030)

Date: 2026-12-18. Scope: `apps/api` (Scentia.Library search gate, Scentia.Catalog search endpoint), `apps/web` (finder).
Design: `docs/superpowers/specs/2026-12-18-visitor-monthly-allowance-design.md`.
Red team and blue team by the same team on our own code. It is not an independent test.

## What was built
- Visitors without an account: 3 finder searches per UTC calendar month per browser, counted in the cookie
  `__Host-scentia-visitor` (Data Protection, purpose `Scentia.Library.VisitorAllowance.v1`, month and count only).
- The per-address daily backstop stays (`library.anonymous_usage`), default raised from 3 to 10.
- 429 `reason = "visitor_monthly"` with `resetsAt` = start of next UTC month; visitor `quota.remainingThisMonth` filled.
- Web: "N free searches left this month", sign-up and sign-in links when a visitor is blocked, the selection saved in
  `localStorage` for 24 hours and restored on the finder (no automatic search).

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-VA-a | Edit or forge the cookie to reset or raise the count | Value is authenticated and encrypted; anything unreadable counts as 0 used, never more than the setting. Test `A_tampered_cookie_counts_as_a_new_browser_and_is_replaced` |
| RT-VA-b | Replay last month's cookie or a cookie with a huge or negative count | Month must equal the current UTC month; count parsed with `NumberStyles.None` (no sign), clamped at 0. Test `Last_months_count_does_not_carry_over` |
| RT-VA-c | Clear cookies or use private windows for endless searches | Per-address daily backstop (10), per-address rate limit and global source budget (T22) still apply. Residual risk accepted in ADR-030 (T65) |
| RT-VA-d | Exhaust a shared address's backstop by sending a used-up cookie many times | A refused month is answered before the address counter is touched. Test `A_used_up_month_is_refused_before_any_address_slot_is_spent` |
| RT-VA-e | Read or steal the cookie from script, another site or plain HTTP | HttpOnly, Secure, SameSite=Strict, `__Host-` prefix (Path=/, no Domain). Test `The_cookie_is_host_bound_http_only_secure_strict_and_expires_with_the_month` |
| RT-VA-f | Use the cookie to track a person | It holds no identifier and is never set for signed-in users. Test `Signed_in_users_never_get_the_visitor_cookie` |
| RT-VA-g | Make a search fail on purpose to keep the count low while still spending source calls | The cookie only advances after success; a failure is refunded as before. Failures are bounded by the same address limits and source budget |
| RT-VA-h | Hostile data in `localStorage` (`scentia-pending-search`) | Read as untyped JSON; only strings kept; only known note ids, intensities, seasons and preferences restored; rendered as text; removed after reading |

## Blue team: tests
- API: `VisitorAllowanceTests` (6 cases, new fixture with 3 a month and an address backstop of 8). Existing visitor tests
  (`AnonymousQuotaTests`, RT-L4, hash-only storage) keep their meaning; the shared fixture sets the monthly allowance high.
- Web: e2e `a visitor who used this month's free searches is asked to sign up and gets the selection back`; the anonymous
  quota text test now expects "this month".

## Verification status
- Web: `npm run lint`, `npm run typecheck`, `npm run check:i18n`, `npm run build` and the full Playwright suite passed in the
  session that wrote this change.
- API: the changed production code compiled with analyzers on (warnings as errors) in that session, but **`dotnet test` could
  not run there** (no access to the NuGet registry). The API tests must pass in CI before merge; until then this gate is open.

## Open items
- Lawyer review: confirm the visitor cookie and the saved selection count as strictly necessary (`DATA_PRIVACY.md`).
- Behind the production proxy the address backstop depends on `Proxy:KnownProxies` being right (T30, M6 pending checks).
