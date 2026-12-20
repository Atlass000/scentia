# Data privacy (KVKK / GDPR) — draft

What personal data Scentia handles, why, where it lives and how it is deleted.
Status: draft, brought up to date on 2026-12-20 for the PostgreSQL system (`apps/api`). Must be reviewed by a lawyer before launch (F9).
Not legal advice. The Firebase version of this document is history (`LEGACY.md`); its rows are gone because that stack no longer exists
and it never had real users.

## Data inventory

The first table lists the community, ranking and seller features (F4 to F7); the second lists the account, library, billing, referral and security data. Both are current.

| Data | Where | Why | What is kept, and when it is deleted |
|---|---|---|---|
| Taste profile for "For you" (free plan) | not stored | Recommendations | computed from the user's favorites on each request and discarded; covered by the favorites export and erase |
| Stored taste profile (F4, paid plans) | PostgreSQL `library.taste_profiles` | Personalised recommendations | liked and avoided note ids, liked scent families, strength, seasons and the five last quiz option ids (ids from our own vocabulary only, no free text); in the data export; deleted by the user (`DELETE /api/v1/me/taste`) or with the account |
| Fragrance ratings (F5) | PostgreSQL `community.ratings` | Community scores | user id, fragrance id, 1-5 stars, created/updated time; only counts and the average are public (average hidden below 5 ratings), never who rated; in the data export; deleted by the user (`DELETE /api/v1/fragrances/{id}/rating`) or with the account |
| Nickname (F5) | PostgreSQL `community.nicknames` | Public name next to reviews, instead of the account name | the nickname the user chose (unique, changeable once a month); shown publicly; in the data export; deleted with the account |
| Reviews and tags (F5) | PostgreSQL `community.reviews` | Public community content | user id, fragrance id, plain text (20 to 1500 characters), fixed tags, moderation status and reason category; published reviews are public with the nickname only (never e-mail, birth date or plan); in the data export; deleted by the user or with the account (no "deleted user" text is left behind). Legal basis and retention to be confirmed with the lawyer |
| Reports of reviews (F5) | PostgreSQL `community.reports` | Notice and action against abusive content | reporter id, review id, reason category, optional note (200 characters); read by moderators only; removed when the review is decided, deleted or erased; reports the user filed are in the export and deleted with the account |
| Collections (F5) | PostgreSQL `community.collections`, `community.collection_items` | Named lists of fragrances, private by default | user id, name (60 characters), description (300), public or private, whether it waits for a moderator (held), moderator reason when rejected, fragrance ids; a public collection shows the nickname only and goes live after a moderator approved it (the first 3 public items of an account); in the data export; deleted by the user or with the account (public page included) |
| Shops, prices and feed logs (F7) | PostgreSQL `catalog.sellers` (with `keep_history`), `catalog.offers`, `catalog.feeds`, `catalog.feed_runs` | Where to buy |none: no personal data (shops, prices, links, counts); kept while the shop is active; offers a feed no longer lists are removed at once |
| Price history and match queue (F7) | PostgreSQL `catalog.offer_price_points`, `catalog.match_candidates`, `catalog.feed_matches` | Show how a price moved ("among prices we saw") and let an admin link shop rows to fragrances | none: no personal data. A price point is shop, variant, size, price, time and source; a queued row is the shop's own brand and name text, size, price and link, plus the admin's id and time on a decision (an admin is staff, not a visitor); price points are stored only for shops that said yes (`keep_history`), at most 4 a day per offer, deleted after 180 days (the newest older point stays so an unchanged price keeps its start), deleted at once when history is switched off for the shop or the shop is deleted; queue rows expire after 30 days unseen and are deleted 90 days later; the public display is off until `Prices:HistoryEnabled` is set |
| Open-data staging (F10) | PostgreSQL `catalog.staging_candidates`, `catalog.source_sync_state` | Hold records from Wikidata, Commons, Open Beauty Facts and admin-imported CSV files until an admin approves or rejects them | none: no personal data. Perfume name, brand, year, source id and address, licence, photo address with the photographer's name as the licence requires (a name Wikimedia contributors published themselves under CC BY or CC BY-SA, shown next to the photo), status, and the deciding admin's id and time (staff). Approved photos are stored as files in `Catalog:Photos:Directory` (no personal data in the file name: it is the fragrance id), with the photographer's name kept only in the database as the licence requires. Rejected rows are kept as rejection memory so a record is not imported again; they can be deleted by an admin on request. The nightly job is off until `Catalog:SourceSync:Enabled` is set |
| Scores and rankings (F6) | PostgreSQL `community.fragrance_scores` | Nightly aggregates per fragrance: weighted rater count, score, confidence label, savers in 30 days, events in 7 and 28 days, update time | no user id and nothing that points to a person; counts under 5 people are never shown; recomputed every night, so erasing a user changes the numbers at the next run; the job reads user ids from ratings, favorites and public collections in memory only to count distinct people |

### Accounts, library, billing, referrals and security (apps/api, since M2 to M5)

| Data | Where | Why | Deleted when |
|---|---|---|---|
| E-mail address, display name, language, password hash (Identity password hasher), lockout counters, confirmation state, created time | `identity.AspNetUsers` | Account, sign-in, security | user | deleted with the account; included in the JSON export (never the hash) |
| Favorites (user id, fragrance id, saved at) | PostgreSQL `library.favorites` | Core feature | user removes it; account deletion |
| Search history (note ids, preference, result ids, time) | `library.search_history` | History feature | the user deletes an entry or clears it; only the newest 50 and nothing older than 12 months is kept; account deletion; a daily job also removes entries older than 12 months for everyone |
| Daily search counts (user id, day, count) | `library.usage_counters` | Plan limits (fair use) | account deletion; rows older than about 2 months are deleted daily |
| Anonymous allowance (SHA-256 of day and address, day, count) | `library.anonymous_usage` | Per-address daily backstop for visitors without an account (ADR-030); the address itself is **not** stored | rows older than two days are deleted on every use |
| Visitor monthly count (month and number, encrypted with Data Protection) | cookie `__Host-scentia-visitor` in the visitor's browser; nothing on the server | 3 finder searches a month for visitors without an account (ADR-030); holds no identifier | expires at the start of the next UTC month; the visitor can delete it at any time. Listed as an essential cookie (`cookies.p1`) |
| Saved finder selection (note ids, filters) | `localStorage` key `scentia-pending-search` in the visitor's browser; nothing on the server | Gives the selection back after a visitor who ran out of free searches signs in | removed when restored; ignored and removed after 24 hours |
| Subscription (user id, plan, status, period end, Stripe customer and subscription id) | `billing.subscriptions` | Paid plans (written only from verified Stripe webhooks) | account deletion also cancels the subscription at Stripe (best effort, logged); Stripe keeps its own records. Card details never reach us (Stripe-hosted checkout) |
| Processed Stripe event ids (event id, type, time) | `billing.stripe_events` | Idempotency | no personal data; kept |
| Invite code, uses and reward days earned | `referrals.codes` | Referral feature | account deletion |
| Who used whose code (redeemer id, inviter id, times) | `referrals.redemptions` | Referral rules (one use per account) | account deletion removes your own row; if the inviter deletes their account the link to them is cleared |
| Reward grant (user id, plan, end date) | `referrals.grants` | Premium reward | account deletion |
| Admin actions (time, admin id, action, target id, changed field values of catalog edits) | `admin.actions` | Accountability and security (ASVS V8, V16): every change an admin makes and every time one looks at a user | append-only, kept; refers to people by id only, holds no e-mail address, password or token. When a person deletes their account their id remains in old rows |
| Security events (time, type, IP address, browser) | `identity.audit_events` | Security (ASVS V16) | IP and browser erased on account deletion or after 12 months (daily job); events deleted after 24 months |
| Authenticator secret (encrypted), time step of last accepted code, hashed recovery codes | `identity.AspNetUsers`, `identity.recovery_codes` | Two-step sign-in (ASVS V6) | user | deleted with the account (recovery codes cascade); only a yes/no is exported |
| Date of birth, 18+ confirmation time, terms version and time, marketing consent time | `identity.AspNetUsers` | Age gate (18+), proof of consent | user | deleted with the account; included in the JSON export |
| Pilot invitation: hash of the code, optional admin label, created, expiry and used time (no link to the account that used it) | `identity.invitations` | Closed pilot (F9) | admin | no personal data; used or expired rows are not exported because they hold nothing about a person |

Access and portability: signed-in users download one JSON file with everything above plus their profile
(`GET /api/v1/me/export`, button on the account page). Erasure: deleting the account first asks every module that stores
user data (through `IUserDataEraser`) to erase it, then deletes the account; an architecture test fails the build if a module
with per-user data has no eraser and exporter.

We do **not** collect phone numbers, precise location, or payment card data (Stripe handles cards).

## Processors and transfers

| Processor | Data | Note |
|---|---|---|
| Hosting provider | everything stored by the API and the web app | planned: an Oracle Cloud Always Free VM (`RUNBOOK.md`, owner decision 2026-12-11), not open yet. Region and any transfer outside Turkey or the EU must be chosen and disclosed before launch |
| E-mail provider (planned: Brevo free tier, F9 design) | recipient address and the mail text (confirmation, reset, marketing if opted in) | not open yet; name it here when switched on |
| Stripe | email, payment data | only for paying users |
| Have I Been Pwned (Pwned Passwords range API) | first 5 characters of the SHA-1 hash of a new password (k-anonymity; no account data, no full hash) | when a password is set or changed |
| Cloudflare Turnstile | browser signals and a challenge token on the sign-up page; our server sends only the token to Cloudflare (no IP, no e-mail) | bot protection at sign-up; disclose in privacy page and cookie notice |
| Scento, Perfume Picks | chosen note names of a search (no name, email or id) when our catalog is thin | fragrance data, see `INTEGRATIONS.md` |
| Error tracking (Sentry) and trace collector (OTLP) | none by design: bodies, cookies, auth headers, query strings, e-mail addresses and IPs are scrubbed before sending (`Observability.cs`) | off unless `Sentry:Dsn` / `OpenTelemetry:Endpoint` is set; name the provider here when switched on |

## Rights and how we honour them

- **Access / export:** a signed-in user downloads one JSON file with everything in both tables (`GET /api/v1/me/export`, account page).
- **Erasure:** `DELETE /api/v1/me` with the password. Every module that stores user data erases it through `IUserDataEraser`, the Stripe subscription is cancelled (best effort, logged), then the account is deleted. An architecture test fails the build if a module with per-user data has no eraser and exporter.
- **Correction:** users change their display name, language, nickname, marketing choice and taste profile in the web app; e-mail change is not built yet.
- **Withdrawing marketing consent:** the account page, or the unsubscribe link in each marketing mail (`POST /api/v1/marketing/unsubscribe`).

## To do before launch

- [ ] Privacy policy and KVKK disclosure text (aydınlatma metni) in Turkish and English, reviewed by a lawyer (drafts exist in the web app)
- [ ] Lawyer review of user content (reviews, collections, nicknames) and of prices and affiliate links
- [ ] Check whether VERBİS registration applies
- [ ] Choose hosting region and mail provider, then update the processors table
- [ ] Decide whether any analytics will be added; none is collected today (no analytics events are stored), so nothing to retain
- [ ] Review the retention periods above with the lawyer
