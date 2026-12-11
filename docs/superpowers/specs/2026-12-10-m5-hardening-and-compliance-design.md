# M5 design: security hardening, compliance and abuse protection

Status: decisions made by owner 2026-12-10 (see section 3); implementation in progress. Date: 2026-12-10.
Source: owner's M5 request list (2026-12-10). Goal: every item either proven already done (with a test) or built, then covered by an M5 Red/Blue gate report.

## 1. Request list mapped to work

| # | Request | Today | M5 work |
|---|---|---|---|
| 1 | Age 18+ | none | Registration requires BOTH the "I am 18 or older" declaration and a date of birth (owner decision). Server rejects under-18 or missing values. Stored: `DateOfBirth`, `AgeConfirmedAt`, terms version; DOB is personal data, listed in DATA_PRIVACY, exported and erased with the account. Terms/Privacy state 18+ only. |
| 2 | Launch e-mail + unsubscribe | no marketing mail | Separate opt-in marketing consent (unchecked by default, never bundled with terms). Every marketing mail carries a signed one-click unsubscribe link plus `List-Unsubscribe` / `List-Unsubscribe-Post` headers. Unsubscribe page works without login. Transactional mail (confirm, reset, receipts) is unaffected. Consent changes are audit-logged. Sending itself needs a mail provider, decided in M6 (free tier). |
| 3 | Cookies | essential cookies only (session, locale) | Consent banner with Accept / Reject / Settings, choice stored in a first-party cookie for 6 months, withdrawable from the footer. No non-essential cookie is set before consent (analytics, if ever added, is gated). Cookie page lists every cookie with purpose and lifetime. EN + TR. |
| 4 | Renewal terms next to pay button | pricing page | Next to every pay/subscribe button: price, billing period, auto-renewal statement, renewal date logic, how to cancel, link to terms. Checkout API requires `acceptedRenewalTerms=true`; server stores the terms version. |
| 5 | No user photo upload | none exists | Keep it that way: no upload endpoint, test asserts no multipart/file endpoint exists; CSP `img-src` stays strict. |
| 6 | Hide API keys, check env vars, check git for leaks | secrets in env/config | Add secret scanning (gitleaks) to CI and run over full git history; startup validation that required secrets exist and are not default/placeholder in Production; `.env*` ignored; `/.env`, `/.git`, `*.config` paths return 404; documented env var list in `docs/ENVIRONMENT.md` with no values. |
| 7 | Protect admin routes, no one can sign up as admin | done in slice 5 | Regression tests kept; add test that no registration payload can set role; web `/admin` guarded server side. |
| 8 | Proper auth, users only see own data | done for /me*, tested | Add a generated authorisation test that walks every endpoint: anonymous, user A touching user B's ids, and non-admin on admin routes. |
| 9 | Sanitize forms, XSS | JSON API, React escaping, nonce CSP | Server-side length/format validation review for every DTO; HTML stripped from free text stored in admin edits; tests with XSS payloads; CSP `unsafe-inline` for styles reviewed. |
| 10 | Rate limiting, secure endpoints, CORS, headers | policies exist, origin check, headers | Audit and test every policy; CORS is same-origin only (test); header test covers HSTS, nosniff, frame-ancestors, referrer, permissions-policy, COOP/CORP; debug/dev pages off in Production (test). |
| 11 | Dependencies update, unused packages | audit report-only, 184 alerts mostly old Firebase code | Update NuGet/npm to patched versions, remove unused packages, make dependency audit blocking for the new apps. Old Firebase code (`app/`, `backend/`, `admin/`) is the source of nearly all alerts: propose deleting it (kept in git history). |
| 12 | Hide exposed files | static host serves only public | Test that source maps, `.git`, `.env`, `appsettings*.json`, swagger are not served in Production. |
| 13 | Secure database, hash passwords | Postgres per-module schemas, Identity PBKDF2 | Document and test: app DB role least privilege per schema, TLS required to DB in Production, backups/restore drill (M6). Password hashing: keep ASP.NET Identity PBKDF2 with current iteration count; evaluate Argon2id (extra dependency) in ADR. |
| 14 | No guessable passwords, no unlimited tries | 12+ chars, common-password list, 5-try lockout 15 min | Extend common list; per-IP login throttling in addition to per-account lockout; progressive lockout for repeated lockouts. |
| 15 | Two-step login | none | TOTP (authenticator app) with recovery codes. **Mandatory for everyone** (owner decision): a signed-in session without a verified second step can only reach the enrolment page and sign-out; enrolment is forced right after e-mail confirmation and first login. Recovery codes (10, single use) are the fallback; admin-assisted reset is audit-logged and needs the admin's own second step. Step-up enforced server side. |
| 16 | Payments cannot be skipped | plan only from signed Stripe webhook | Fix RT-B-a (second checkout while subscribed is refused server side, idempotency key). Tests: client can never set plan, success redirect grants nothing, webhook replay/forgery rejected. |
| 17 | Full security audit | per-slice gates | M5 gate report: ASVS L2 checklist walk-through, automated scans (dependency, secret, container, ZAP baseline on staging), Red/Blue round. Not an independent pentest (that is M7). |

Also from earlier open items: disposable e-mail block and human check for referral farming (RT-R-a), session lifetime policy.

## 2. Order of work (small PRs, each with tests, each reported)
1. Compliance: 18+, cookie consent, renewal terms, marketing consent + unsubscribe.
2. Authentication: TOTP + recovery codes, admin enforcement, login throttling, session lifetime.
3. Payments: RT-B-a fix and payment-bypass tests.
4. Hardening: headers/CORS/files/debug tests, secret scanning, env validation, authorisation matrix test, form/XSS tests.
5. Dependencies: updates, unused removal, blocking audit; decide on deleting old Firebase code.
6. Abuse: disposable e-mail block, referral human check.
7. M5 gate report and close-out.

## 3. Decisions (owner, 2026-12-10)
- Age: declaration AND date of birth, both required.
- Two-step login: mandatory for everyone.
- Old Firebase code (`app/`, `backend/`, `admin/`): delete (stays in git history).

## 4. Honest limits
No system is leak-proof. M5 shows each control with a passing test and a documented residual risk. Legal texts (terms, privacy, consumer renewal wording, age rules) are drafts until a lawyer reviews them before launch.
