# Threat model: Identity module (M2)

Method: STRIDE per asset, plus abuse cases. Written in M2, reviewed at every milestone gate (`SECURITY_GATE.md`).
Scope: sign-up, e-mail confirmation, sign-in, session, password reset and change, account deletion, audit log.
Out of scope until later milestones: payments, catalog admin, hosting (M6), social sign-in.

## Assets

| Asset | Why it matters |
|---|---|
| Password hashes (`identity.AspNetUsers`) | Offline cracking if the database leaks |
| Session cookie `__Host-scentia` | Whoever holds it is the user |
| E-mail links (confirm, reset) | A reset link is a password |
| Personal data (e-mail, display name) | Privacy, legal duty (see `DATA_PRIVACY.md`) |
| Data protection keys (`DataProtectionKeys` table) | Forging cookies and tokens if stolen |
| Audit log | Evidence for investigations; must not become a leak itself |

## Trust boundaries

Browser, then Next.js (same-origin proxy for `/api/*`), then the ASP.NET Core API, then PostgreSQL, and the SMTP relay.
The browser is untrusted. The web app holds no secrets and no tokens (the cookie is HttpOnly).

## Threats and controls

| # | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T1 | Spoofing | Password guessing / credential stuffing | Lockout after 5 failures for 15 min; per-IP rate limit on every auth endpoint (429); 12+ character minimum and common-password list | `LoginTests`, `RateLimitTests`, `RegistrationTests` |
| T2 | Spoofing | Finding out who has an account (enumeration) | Same answer and similar work for known, unknown and unconfirmed addresses on register, login, forgot-password and token endpoints | `RegistrationTests`, `LoginTests`, `AccountTests` |
| T3 | Spoofing | Stolen or guessed session | Random cookie, HttpOnly, Secure, SameSite=Strict, `__Host-` prefix; idle 30 min, absolute 12 h; security stamp checked on every request | `LoginTests`, `AccountTests` |
| T4 | Tampering | CSRF on state-changing requests | SameSite=Strict plus an Origin check that rejects any other origin | `LoginTests.Cross_origin_*` |
| T5 | Tampering | Mass assignment (client sets role, confirmed flag, id) | Request records contain only the fields we accept; extra JSON is ignored | `RegistrationTests.Extra_json_fields_*` |
| T6 | Tampering | Header injection through the display name in mail | Name is validated and mail headers are built by MailKit, not by string concatenation | `RegistrationTests` |
| T7 | Repudiation | "I never changed my password" | Audit log for sign-in, failure, logout, confirm, reset request, reset, change, delete (no passwords, no e-mail addresses) | `LoginTests`, `AccountTests` |
| T8 | Information disclosure | Stack traces and internals in errors | Problem-details responses only; exception handler; no stack traces | `HealthTests` |
| T9 | Information disclosure | Route discovery by anonymous callers | Deny-by-default: unknown routes answer 401 like protected ones | `HealthTests`, `ArchitectureTests` |
| T10 | Information disclosure | Leaked reset or confirmation link | Data-protection tokens; reset links 1 h, confirmation links 24 h; bound to the security stamp; a password change kills older links and sessions | `AccountTests` |
| T11 | Denial of service | Huge inputs to the hasher; request floods | Length caps (128 for passwords, 254 for e-mail, 2048 for tokens); 64 KB body limit; rate limiting | `RegistrationTests`, `LoginTests`, `RedTeamTests` RT-09 |
| T12 | Denial of service | Mail flooding a victim through forgot-password | Per-IP rate limit. Residual risk: many IPs can still send a few mails; per-address throttling is planned (see below) | `RateLimitTests` |
| T13 | Elevation of privilege | Forgotten authorization on a new endpoint | Fallback policy requires sign-in; an architecture test lists every anonymous endpoint; adding one needs a code change to the list | `ArchitectureTests` |
| T14 | Elevation of privilege | Layering shortcuts (domain talking to the database) | Architecture tests on namespaces | `ArchitectureTests` |
| T16 | Spoofing | Pre-hijacking: attacker registers the victim's address with a password they know | The password is chosen only on the confirmation page (after the mailbox is proven); a link cannot set a password on a finished account | `RedTeamTests` RT-01, RT-02 |
| T17 | Information disclosure | IP and browser data kept after account deletion | Erased from the audit log on deletion | `RedTeamTests` RT-07 |
| T15 | Tampering | Stale session after password change | Security stamp validated on every request (interval zero) | `AccountTests.Change_password_*` |

## Catalog module (M4 slice 1)

Anonymous visitors can search and read the catalog; the catalog fills itself from an outside source (Scento) when a search finds
too little. New assets: the availability of the source's goodwill (our quota), the integrity of stored catalog text.

| Id | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T20 | Tampering | Hostile text or links from a source reach visitors (XSS, `javascript:` links) | Source text is capped and stripped of control characters; links kept only if `https` on the allowed host; React renders text, never HTML; the UI shows a link only if it is `https` | `CatalogUnitTests` (extractor), `CatalogApiTests.Hostile_source_data_*`, `catalog.spec.ts` RT-C1, RT-C2 |
| T21 | Spoofing | Source answer redirects us to another host (SSRF) | Host fixed in configuration; redirects disabled; answers cannot name hosts we call | `CatalogApiTests.Redirects_*` |
| T22 | Denial of service | Visitors make us hammer the source, or exhaust memory/CPU with huge answers | Per-IP limit on searches (20/min), global source budget (30 requests/min), 1 request/s pacing, 1 MB answer cap, depth/node caps, 25 s deadline per search | `CatalogRateLimitTests`, `CatalogRedTeamTests` (budget, parallel searches), `CatalogApiTests.Oversized_*` |
| T23 | Tampering | SQL injection through search or id parameters | Notes checked against the vocabulary, ids against `^[a-z0-9-]{1,200}$`, EF Core parameters only | `CatalogApiTests.Bad_input_*`, `Unknown_or_malformed_ids_*` |
| T24 | Information disclosure | A public cache stores a response with a session cookie or internal error | Catalog answers never set cookies; errors are problem details without internals | `CatalogRedTeamTests.Catalog_answers_never_set_cookies_*` |
| T25 | Elevation of privilege | A new anonymous endpoint added by accident | Allow-list test lists every anonymous endpoint and requires a rate limit on each `/api/` one | `ArchitectureTests` |
| T26 | Spoofing | A client forges the page language through a header | The proxy deletes any client `x-locale` and sets its own from the address | `catalog.spec.ts` RT-C3, RT-C4 |

## Library module (M4 slice 2)

New assets: favorites, search history and usage counts of each user; the plan limits themselves.

| Id | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T27 | Information disclosure / Elevation | User A reads or changes user B's favorites or history (IDOR) | The user id always comes from the session, never from the URL or body; ids in the URL are only fragrance or history-entry ids and are always combined with the session user id | `LibraryTests` RT-L1 |
| T28 | Tampering | Cross-site request changes favorites with the victim's cookie | SameSite=Strict cookie plus the Origin check on every non-GET request | `LibraryRedTeamTests` RT-L3 |
| T29 | Repudiation / Fraud | Going over plan limits with parallel requests | Per-user advisory lock around the counter and the favorites count; tested with 30 parallel searches and 6 parallel saves | `LibraryQuotaTests`, `LibraryFavoritesTests` |
| T30 | Spoofing | Visitor resets the anonymous allowance with forged `X-Forwarded-For` | Forwarded headers are ignored until hosting configures a trusted proxy (M6); the key is the connection address | `LibraryRedTeamTests` RT-L4 |
| T31 | Information disclosure | Personal answers (quota, history, export) stored by a shared cache | `no-store` on all of them (search answers are `private, no-store`) | `Personal_answers_are_never_cacheable_by_others`, `LibraryQuotaTests` |
| T32 | Information disclosure | Account deletion leaves personal data in another module | Deletion calls every `IUserDataEraser` first; architecture test requires an eraser and exporter in each module with per-user data | `ArchitectureTests`, `Export_contains_*_deletion_erases_everything` |
| T33 | Privacy | The address of anonymous visitors stored | Only a SHA-256 hash of day and address is kept, two days at most | `Anonymous_usage_stores_only_a_hash_*` |

## Billing module (M4 slice 3)

New assets: the subscription state (which decides plan limits), Stripe keys and the webhook secret.

| Id | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T34 | Spoofing / Elevation | Forged webhook gives a free user a paid plan | HMAC-SHA256 signature over the raw body, constant-time compare, 5 minute window; the plan changes only from a verified webhook, never from the browser | `BillingApiTests` (forged, tampered, replayed, unsigned), `WebhookSignatureTests` |
| T35 | Tampering | Replayed or out-of-order events undo a newer state | Event ids stored (idempotent), events older than the newest applied are ignored, one transaction with an advisory lock per customer | `The_same_event_twice_*` |
| T36 | Tampering | Client picks its own price | Client sends only plan and interval; the price id comes from our allow-list; an unknown price in an event gives no paid plan | `Checkout_maps_plan_*`, `A_price_that_is_not_on_our_list_*` |
| T37 | Elevation | Buying or managing for another user | User id from the session only; the portal uses the customer id stored for that user | `One_user_can_never_reach_*` |
| T38 | Information disclosure | Stripe key or webhook secret leaks | Only in configuration/secret store, never logged or returned; bodies are not logged; the API refuses to start with a live key unless `Billing:AllowLive` | `BillingSafetyTests` |
| T39 | Denial of service | Webhook flood | Per-address rate limit, 64 KB body cap, no work before the signature check | `Webhook_flood_*`, `Garbage_and_oversized_*` |
| T40 | Privacy | Deleted account keeps billing | Deletion cancels the Stripe subscription and removes the rows; export lists them | `Export_includes_the_subscription_*` |

## Referrals module (M4 slice 4)

New assets: invite codes, the redemption links between people, free Premium grants.

| Id | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T41 | Elevation / Fraud | Guessing codes to get free Premium | 8 characters from a 31 symbol alphabet (about 8.5e11 codes), random from a cryptographic generator; redeem limited to 5 a minute per address; unknown and malformed codes answer the same | `Guessing_codes_is_cut_off_*`, `Every_rejection_*` |
| T42 | Fraud | Using a code twice, using your own, or racing the last slot | Unique redeemer, own-code rule, advisory lock per code | `Parallel_redeems_of_the_last_slot_*`, `Every_rejection_*` |
| T43 | Fraud | Paying the reward twice with parallel first searches | Payout locks both people (fixed order, no deadlock) and checks `rewarded_at` inside the transaction | `Parallel_first_searches_pay_the_reward_only_once` |
| T44 | Fraud | One person farms rewards with many accounts | Confirmed e-mail needed, 7 day window, 50 uses a code, inviter cap 360 days, rewards only after a real search. Not fully solved: each fake account still gets 30 days (see gate report RT-R-a) | `The_inviter_cap_*` |
| T45 | Information disclosure | Learning who invited whom | Answers never name the other person; ids are not returned | `ReferralView` has no user ids |
| T46 | Privacy | Deleted inviter stays linked to other people | Deletion removes code, grant and redemption and clears the inviter link on others' rows | `Export_lists_the_referral_data_*` |

## Admin area (M4 slice 5)

New assets: the power to hide or edit catalog data, to see user addresses and to lock accounts; the admin accounts themselves.

| Id | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T47 | Elevation | A normal user reaches an admin endpoint | Policy `admin` on the whole `/api/v1/admin` group (deny by default, no anonymous), role re-read from the database on every request; a test walks every admin endpoint and expects 401 signed out and 403 for a normal user | `Every_admin_endpoint_*` |
| T48 | Elevation | Becoming admin through the app | There is no endpoint or screen for it: the role is applied only from `Admin:Emails` at startup, only to confirmed accounts, and removed from everyone else | `The_configured_list_is_the_only_source_*` |
| T49 | Elevation | A revoked admin keeps working until the cookie expires | The role is checked in the database each request | `Taking_the_role_away_*` |
| T50 | Repudiation | An admin changes things or reads personal data without trace | Every change and every view of a single user is written to an append-only audit trail (no update or delete in code, no write endpoint); the trail is readable in the panel | `The_audit_trail_can_only_be_added_to_and_read`, `AdminCatalogTests`, `AdminUserTests` |
| T51 | Tampering | A stolen admin session locks users or changes data silently | Lock, unlock and sign-out need the admin's password again (wrong tries count towards the normal lockout); admins cannot be changed through the panel; two-factor sign-in for admins is planned for M5 | `Locking_needs_the_password_*`, `Guessing_the_admin_password_*` |
| T52 | Injection | Search or edit text used as a query or stored as markup | Parameterised queries, `%` `_` `\` escaped in LIKE, field whitelist with length caps and control characters refused, the web renders everything as text | `Search_treats_wildcards_*`, `Invalid_edits_*` |
| T53 | Information disclosure | The panel leaks secrets | Admin user views show no hashes, stamps, IP addresses or Stripe ids; answers are `no-store`; the area is `noindex` | `An_admin_finds_users_*`, `Admin_answers_are_never_cacheable_*` |

## Accepted and open risks (for the owner)

1. **Forgot-password response time.** Known addresses send a mail, unknown ones do not, so a patient attacker could measure the
   difference. Fix planned with a background mail queue (M4); until then the rate limit makes mass probing impractical.
2. **Per-address throttling** of reset mails is not implemented yet (only per IP). Planned M4.
3. **Client IP behind a proxy.** Rate limiting and the audit log use the connection address. Forwarded headers must be configured
   with the real proxy at hosting time (M6), otherwise all users look like one address.
4. **Data protection keys are stored unencrypted in the database.** Acceptable for development; encrypt them with a key from the
   host secret store in M6.
5. **No breached-password online check** (k-anonymity API) yet; we use a local common-password list. Revisit in M4.
6. **No MFA yet.** The module is MFA-ready; TOTP is scheduled after launch scope is agreed.
7. **Audit log has no retention job yet** (M6), and no alerting on bursts of failures (M6).

The M2 gate results are in `docs/security-gates/M2-identity.md`.

## M5 additions (2026-12-10)

| Id | Threat | Control |
|---|---|---|
| T54 | Stolen or guessed password gives a session | Two-step sign-in for everyone: the password only opens a short-lived pending cookie, the real session needs a one-use TOTP code or recovery code |
| T55 | Guessing codes | Wrong codes count toward the same 5-try / 15-minute lockout as passwords; the lockout counter is not reset by a correct password while two-step is on |
| T56 | Replaying a captured code | The time step of the last accepted code is stored; the same or an older step is refused (concurrency stamp makes parallel use race safely) |
| T57 | Database leak exposes second-factor secrets | Secret encrypted with Data Protection; recovery codes stored only as hashes. Residual: the Data Protection keys sit in the same database until M6 (key encryption with a host secret) |
| T58 | Lost device locks the owner out | 10 single-use recovery codes, shown once, regenerated only with the password; mail is sent when one is used or new ones are made. Residual: no admin-assisted reset yet (operator database procedure only) |
| T59 | Minors using the service | 18+ declaration and date of birth required at sign-up, checked on the server |
| T60 | Marketing mail without consent or without exit | Separate unticked opt-in, signed non-expiring unsubscribe link and RFC 8058 one-click headers on every marketing mail, preference in the account page |
| T61 | Paying twice | One open checkout per user (transactional lock), second subscription for a paying user is cancelled at Stripe |
| T62 | Fake-account farming for invite rewards | Throw-away mail domains refused. Residual: any domain the attacker owns still works; a human check needs an outside service (M6 decision) |
| T63 | Unsafe production settings | The API refuses to start in Production with http links, `AllowedHosts=*`, no database TLS, no mail TLS, migrate-on-start, two-step off, or a live Stripe key without the explicit switch |
| T64 | Visitor raises the monthly allowance by editing or forging the visitor cookie | The value is encrypted and authenticated with Data Protection (purpose-bound key); a missing, tampered, foreign or previous-month value counts as 0 used and can never exceed `Library:AnonymousMonthlySearches`; tests `A_tampered_cookie_*`, `Last_months_count_*` |
| T65 | Visitor clears cookies or opens private windows for endless free searches | Bounded by the per-address daily backstop (`Library:AnonymousDailySearches`, default 10), the per-address rate limit and the global source budget (T22); a refused month uses no address slot (`A_used_up_month_*`). Residual: a new network address gives a new daily backstop |
| T66 | Visitor cookie used to track people | Holds only a month and a number, no identifier; HttpOnly, Secure, SameSite=Strict, host-bound (`__Host-`), expires with the month; never set for signed-in users (`Signed_in_users_never_*`) |

## STRIDE review F1 (2026-12-18)

Review of identity, payment and admin against the code as of today. Only mitigations found in the code are listed (checked by reading the code and
searching for the named setting or test). Gaps are open items, not accepted risks, until the owner says so.

| STRIDE | Existing mitigation (in code) | Gap |
|---|---|---|
| Spoofing | Identity: lockout 5 tries / 15 min (`IdentityModule`), cookie `__Host-scentia` HttpOnly, SameSite=Strict, security stamp checked every request, TOTP two-step for everyone (`Security:TwoFactor:Required`, Production refuses to start without it). Payment: webhook HMAC-SHA256, constant-time compare, replay window (`WebhookSignature`). Admin: role only from `Admin:Emails`, re-read from the database per request | Mail flooding per address is not throttled (only per IP, T12). Anonymous allowance is keyed by connection address; behind a proxy it depends on `Proxy:KnownProxies` being right on the real server (not tested there yet) |
| Tampering | `OriginCheckMiddleware` plus SameSite=Strict against CSRF; request records accept only known fields; price ids from our own allow-list; admin edits limited to a field whitelist and written to the audit trail with old and new values | None found in code. CSRF defence relies on the browser sending `Origin`; requests without it are allowed by design (no ambient cookie risk for non-browsers) |
| Repudiation | Identity audit log (no passwords or addresses); billing events stored by id; `admin.actions` is insert-only (`REVOKE UPDATE, DELETE` in `infra/prod/db-roles.sql`, no write endpoint) | Billing keeps event ids but no separate, user-visible payment history or admin-style audit of subscription changes. No alerting on bursts of failed logins or webhook failures (listed as planned in `SECURITY_GATE.md`) |
| Information disclosure | Problem-details errors only; anonymous routes on an allow-list (architecture test); `no-store` on personal and admin answers; admin user view without hashes, stamps, IPs or Stripe ids; Stripe key refused if live without `Billing:AllowLive`; data-protection keys encrypted with a certificate | Backups are not encrypted on disk (M6-b). Observability (F1 item 1) is not in the code yet, so "no secrets in logs" cannot be checked for traces and metrics: pending: verify after the code lands |
| Denial of service | Per-IP rate limits on auth, catalog, billing webhook, referral redeem and admin groups; 64 KB body cap; length caps on passwords, e-mail and tokens; webhook does no work before the signature check | No load test on the real server. Reset-mail per-address throttling missing (see Spoofing) |
| Elevation of privilege | Fallback policy requires sign-in; policy `admin` on the whole admin group, tested by walking every endpoint; user id always from the session; admins cannot be locked or changed from the panel; lock, unlock and sign-out need the admin's password again; API database role `scentia_app` has no DDL | Admin two-step sign-in is covered by the mandatory 2FA rule today, but ADR-029 (proposed) would make it optional for users: if confirmed, a test must prove it stays required for admins. Items 6 and 7 under "Accepted and open risks" above are outdated (two-step sign-in and the retention job exist now); the text should be corrected |

Open items from this review are tracked in `docs/security-gates/F1-base.md`.
