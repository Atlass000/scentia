# Security model

Who can do what in Scentia, and where it is enforced. Describes the current system (ASP.NET Core API, Next.js web, PostgreSQL).
Last reviewed: 2026-12-20. The Firebase version of this document (Firestore rules, Cloud Functions, App Check) is history: see `LEGACY.md`.
Deeper material: `THREAT_MODEL.md` (threats and tests), `SECURITY_ASVS.md` (requirement status), `security-gates/` (Red/Blue reports per milestone and phase).

## Actors

| Actor | How identified | Can |
|---|---|---|
| Visitor | no session | Public catalog, fragrance pages, rankings, collections shared publicly, natural-language catalog search, the finder up to the visitor allowance (3 searches a month per browser, ADR-030) |
| User | session cookie `__Host-scentia` after e-mail + password and two-step sign-in | Own profile, favorites, history, taste profile, ratings, reviews, nickname, collections, referral, subscription, data export and account deletion; read everything a visitor can |
| Admin | a confirmed account that holds the `Admin` role (granted only from the `Admin:Emails` list at start-up; two-step sign-in applies to every account today, and ADR-029 keeps it required for admins) | Everything under `/api/v1/admin/*`: users (lock, unlock, sign out, reset two-step), catalog edits and review, sellers, offers and feeds, moderation, pilot invitations, audit log |
| Payment provider | Stripe signature on `POST /api/v1/billing/webhook` | Change a subscription, nothing else |
| Server jobs | in-process hosted services | Nightly scores, retention cleanup, catalog refresh, price feeds; they have no HTTP surface |

There is no separate moderator role yet; moderators are admins.
Social sign-in (Google, Apple) and passkeys are not built; ADR-029 names passkeys as a later option.

## Authentication and sessions

- Sign-in: e-mail + password (12 characters minimum, breach check against Pwned Passwords range API, lockout after 5 failures for 15 minutes), e-mail confirmation, then two-step sign-in (`Security:TwoFactor:Required`, default true, refused off in Production).
- Sign-up has a human check (Cloudflare Turnstile) and, in the closed pilot, a one-time invitation code (`Pilot:InviteRequired`).
- Session cookie `__Host-scentia`: HttpOnly, Secure, SameSite=Strict, path `/`; idle timeout 30 minutes (sliding), absolute 12 hours. The API answers 401 or 403, never a redirect.
- Browser to API goes through the Next.js app (BFF), so no token is in `localStorage` and there is no CORS surface. `OriginCheckMiddleware` rejects state-changing requests whose `Origin` is not `Web:BaseUrl`.
- Deny by default: the fallback authorization policy needs a signed-in user; public endpoints say `AllowAnonymous` explicitly, and an architecture test keeps the list of those.
- Admin policy `admin` re-reads the role from the database on each request. Sensitive admin actions (lock, unlock, sign out, reset two-step) ask for the admin's password again.

## Trust boundary: what a client may do

| Area | Rule | Enforced in |
|---|---|---|
| Every `/api/v1/me*` route | signed-in user, user id taken from the session, never from input, rate limited (`me` policy) | endpoint groups, `AGENTS.md` rule 1, tests per endpoint |
| Privileged data (plan, expiry, usage counters, referral rewards, Stripe ids) | written only by server code: Billing from verified webhooks, Referrals by its service | module ports; clients have no endpoint that sets them |
| Ratings, reviews, collections | owner only; a review is public only after moderation rules; reports need a signed-in account | `Scentia.Community` |
| Catalog edits, sellers, offers, feeds, moderation, invitations | admin policy and rate limit `admin` | `Scentia.Admin` endpoints; `AdminAccessTests` walk every `/api/v1/admin*` route |
| Account deletion and export | the user, with password for deletion; every module erases and exports through `IUserDataEraser` and `IUserDataExporter` | architecture test fails if a module with user data lacks them |
| Module access | modules reference only `Scentia.Contracts`; Application never references Infrastructure | architecture tests (NetArchTest) |

Rate-limit policies (per address unless noted, defaults): `auth` 10 a minute, `public` 120, `me` 120, `search` 20, `admin` 60, `redeem` 5, `webhook` 300. Tuning keys are `RateLimit:*PerMinute`.

## Payments and referrals

| Rule | Where |
|---|---|
| Checkout and portal only for allow-listed Stripe price ids (`Billing:Prices:*`); an unknown price never grants a plan | `PlanCatalog`, `BillingService` |
| Webhook checks the Stripe signature and is idempotent per event id (`billing.stripe_events`) | `WebhookProcessor` |
| Test keys only until the owner approves live payments; `sk_live_` is refused unless `Billing:AllowLive=true` | `BillingModule`, `ProductionSettingsCheck` |
| Referral: random code, one redemption per new account, not your own code, maximum uses per code (default 50), reward days (default 30) with an inviter cap (default 360 days) | `ReferralService`, `ReferralOptions` |

## Secrets and configuration

- Names and rules: `ENVIRONMENT.md`. Values live in the host's secret store or git-ignored `.env*` files, never in git; CI runs gitleaks.
- `ProductionSettingsCheck` stops the API at start-up in Production on unsafe values (no TLS to the database, `AllowedHosts=*`, two-step off, live Stripe key without approval, and so on).
- Browser code only gets `NEXT_PUBLIC_*` values, none of which is a secret. The web container reads `TURNSTILE_SITE_KEY` at run time.
- Security headers: API `X-Content-Type-Options`, `Referrer-Policy: no-referrer`, a closed CSP, COOP and CORP; web adds HSTS and a per-request CSP nonce (`proxy.ts`), no inline styles.

## Audit and detection

- `identity.audit_events`: sign-in, lockout, password and two-step events with IP and browser (erased after 12 months or on account deletion, events dropped after 24 months).
- `admin.actions`: append-only record of every admin change and every look at a user.
- Logs are structured JSON without query strings, headers or bodies; Sentry and OpenTelemetry are off unless configured and scrub personal data.

## History

The Firebase version closed its own list of holes in phase 1 and M0 (client-writable plan fields, referral grants from the client, `cancelSubscription` IDOR, price allow-list, idempotent webhook, admin gate, account-deletion trigger). Those fixes were ported as behaviour into the new Billing, Referrals and Identity modules and their tests; the old rules and functions are gone with the code (`LEGACY.md`).

## Known gaps

Open findings are kept in the newest gate report of each phase (`security-gates/`), not here, so they do not go stale. At the time of writing the main ones are: legal review of user content and prices before launch (F5-h, F7-a), no independent penetration test yet (needs the owner's approval, F9 design), production hosting checks pending the real server and domain (`security-gates/M6-infra.md`), and the dependency audit to repeat before launch.
