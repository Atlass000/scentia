# Decisions (ADR log)

Short architecture decision records. Newest last. Each entry: context → decision → consequences.
Merges ADR_INDEX and DECISIONS into one file; add an entry in the same PR as the change.

---

## ADR-001 · GitHub is the single source of truth — 2026-11-25 · accepted

**Context.** The code existed both in a local folder (`SCENTIA_FINAL`, not under git) and in
`Atlass000/scentia`; they had already drifted (different READMEs).
**Decision.** GitHub is the only source of truth. `main` is always releasable; every phase
or fix is a branch + PR; CI must be green to merge. Local folders are git clones.
**Consequences.** History, review and rollback for every change; the local folder must be
converted into a clone once (phase 1).

## ADR-002 · Free, licensed data only; no Fragrantica scraping — 2026-11-25 · accepted

**Context.** Fragrantica has no public API; its terms forbid scraping and using its content
for AI/retrieval without written consent. The owner does not want to pay for data.
**Decision.** Catalog data comes only from free sources whose terms allow our use
(candidates: Perfume Picks, ScentVerdict, ScentRev free tier, Aromatheca CC BY 4.0, Scento),
plus contributions from our own users. We email each source for written permission before
commercial launch. Prices are not stored; we link to stores instead.
**Consequences.** Smaller catalog at first; attribution required (e.g. CC BY). Sources and
licences are recorded in `docs/INTEGRATIONS.md` (phase 2).

## ADR-003 · Privileged fields are server-only (approach A) — 2026-11-25 · accepted

**Context.** Clients could write their own `subscription`, expiry and counters, and the
referral flow granted Premium from the client.
**Options.** (A) rules allow-list + move privileged writes to Cloud Functions;
(B) split user data into a public profile + server-only private doc; (C) only forbid the
`subscription` field.
**Decision.** A. B costs about twice the work for little extra safety; C leaves the referral hole.
**Consequences.** See `docs/SECURITY_MODEL.md`. Counters are maintained by triggers and
`rateLimit.ts`; referrals by the `applyReferralCode` callable.

## ADR-004 · No fabricated content — 2026-11-25 · accepted

**Context.** The AI prompt asked for reviews that "sound like real Fragrantica reviews", shown
as "Community Reviews". That misleads users and violates store and consumer rules.
**Decision.** Generated reviews, ratings, quotes and prices are never shown. Until phase 5,
the reviews section shows an honest empty state.

## ADR-005 · Email-link sign-in instead of SMS — 2026-11-25 · accepted (built in phase 4)

**Context.** Firebase phone auth is billed per SMS beyond a small daily free amount.
**Decision.** No phone sign-in. Offer email link (passwordless) + Google, Apple, Facebook.
A phone number may later be an optional, unverified profile field.

## ADR-006 · 22 docs instead of 48, written when needed — 2026-11-25 · accepted

**Context.** A list of 48 planned docs is too many for one developer to keep current.
**Decision.** Merge overlapping docs and write each when its phase starts:

| When | Docs (merged docs in brackets) |
|---|---|
| Phase 1 | PROJECT_BRIEF (PRODUCT, SCOPE, PERSONAS) · AGENTS.md + CLAUDE.md (AI_WORKFLOW) · DECISIONS (ADR_INDEX) · SECURITY_MODEL (AUTH_MODEL) · DATA_PRIVACY |
| Phases 2–3 | DATABASE_SCHEMA (DOMAIN_MODEL) · INTEGRATIONS · MIGRATION_STRATEGY · GLOSSARY — written in phase 2 |
| Architecture | SYSTEM_ARCHITECTURE (TECH_STACK, DATA_FLOW, MODULE_BOUNDARIES) · IMPLEMENTATION_PLAN (TASK_BREAKDOWN) |
| Each feature | USER_STORIES (ACCEPTANCE_CRITERIA) · BUSINESS_RULES · API_CONTRACT |
| Phases 5–6 | DESIGN_SYSTEM (COMPONENT_LIBRARY, UI_UX_SPEC) · NAVIGATION · ACCESSIBILITY |
| Testing | TEST_STRATEGY (TEST_DATA_STRATEGY, QUALITY_GATES) · ERROR_HANDLING · PERFORMANCE_BUDGET (NON_FUNCTIONAL_REQUIREMENTS) |
| Phase 7 | DEPLOYMENT (ENVIRONMENT) · OBSERVABILITY · RELEASE_CHECKLIST · RUNBOOK (INCIDENT_RESPONSE) |
| Not now | SCALABILITY, CONTEXT_MAP, FUNCTIONAL_REQUIREMENTS, USER_JOURNEYS |

## ADR-007 · Security rules are tested in CI — 2026-11-25 · accepted

**Context.** Rules are the main security boundary. The Firestore emulator jar cannot be
downloaded from Claude cloud sessions.
**Decision.** `@firebase/rules-unit-testing` suite in `backend/test/rules`, run by GitHub
Actions on every PR (Java 21 + emulator). Pure business logic is unit-tested with jest.

## ADR-008 · Plan limits — 2026-11-25 · accepted (Claude's proposal, owner may change)

Free 3/day · 15/month · 5 favorites; Essential 10/day · 100/month; Premium 100/day · unlimited.
Enforced in `backend/functions/src/utils/rateLimit.ts`, mirrored in `app/src/constants/planLimits.ts`.
Replaces an inconsistent "5/day but 3/month" free limit.

## ADR-009 · Payments: Stripe stays for now — 2026-11-25 · open

**Context.** Apple and Google generally require their own in-app purchase systems for digital
subscriptions sold inside the app; the app currently uses Stripe.
**Decision.** Keep Stripe until the owner decides whether a paid plan stays. If it does,
decide between store billing (e.g. via a wrapper such as RevenueCat) and web-only checkout
before phase 7. App Store submission is blocked on this decision.

## ADR-010 · Note vocabulary lives in code, not in Firestore — 2026-11-25 · accepted

**Context.** The phase-2 design proposed a `notes` collection. Normalization must be
deterministic and identical on server and app.
**Decision.** `notes.json` in the repo (server copy + identical app copy, enforced by a test).
Changes go through PRs. **Consequence.** Adding a note needs an app release for the finder to show
it; matching on the server improves immediately after a functions deploy.

## ADR-011 · Search uses our catalog + ranking, not an LLM — 2026-11-25 · accepted

**Context.** Claude generated the recommendations (cost per search, could invent perfumes).
**Decision.** `searchFragrances` ranks real catalog records by note overlap (exact 3, same family 1)
and enriches the catalog from sources on demand. The Anthropic SDK is removed. Phase 3 improves
ranking; an LLM may return later only for clearly labelled text, never for facts.

## ADR-012 · Contract tests against live sources, outside PR CI — 2026-11-25 · accepted

**Context.** Source response shapes are not fully documented and this workspace cannot reach them.
**Decision.** Defensive adapters + `contract.yml` (on adapter changes and weekly) that call the
real services and record responses. Kept out of PR CI so a third-party outage never blocks a merge.
The first live run found two real mismatches (`slug_or_name`, "Agarwood (Oud)") — fixed.

---

## ADR-013 · Rebuild on a new stack; Firebase code is frozen — 2026-12-09 · accepted (owner, 2026-12-09)

**Context.** The owner chose a long-term, company-grade stack: Next.js + TypeScript + Tailwind,
C# / ASP.NET Core, PostgreSQL, Docker, Python only when needed, modular monolith with Clean
Architecture, OWASP ASVS. The product is not live yet (to be confirmed by the owner), and the
owner wants web first, native apps later.
**Decision.** Greenfield rebuild in this repo under `apps/web` and `apps/api`. The Expo/Firebase
code (`app/`, `backend/`, `admin/`) is frozen: no new features, kept as behaviour reference and
archived when the new system reaches parity. No dual-running, no data migration unless the
owner reports real users.
**Consequences.** The Firestore-specific parts of ADR-003, ADR-007, ADR-010 and ADR-012 are
replaced by ADR-014–018; ADR-001, 002, 004, 005 (email sign-in), 008, 011 still apply.
The "free Firebase quota" constraint in PROJECT_BRIEF no longer holds: hosting has a monthly cost.

## ADR-014 · Modular monolith, Clean Architecture — 2026-12-09 · accepted (owner, 2026-12-09)

One deployable ASP.NET Core API, one PostgreSQL database, five modules (Identity, Catalog,
Billing, Referrals, Admin) with their own schema, public interface and no cross-module table access.
Layers per module: Domain → Application → Infrastructure, API on top. Details in `SYSTEM_ARCHITECTURE.md`.
Extraction into services is allowed only when measured load requires it.

## ADR-015 · Authentication: ASP.NET Core Identity, cookie session for the web — 2026-12-09 · accepted (owner, 2026-12-09)

**Options.** (A) ASP.NET Core Identity with Google/Apple external logins and email-link/password;
(B) a hosted identity provider (Auth0, Clerk, Entra External ID); (C) self-made.
**Decision.** A, because it keeps users in our PostgreSQL, costs nothing per user and fits ASVS L2
(password hashing, lockout, MFA hooks). Web uses an HttpOnly, SameSite, Secure session cookie
issued by the API (BFF pattern via Next.js), not tokens in localStorage. Revisit B if a mobile app
or SSO is needed. No SMS sign-in (ADR-005 stays).

## ADR-016 · Security standard: OWASP ASVS Level 2 — 2026-12-09 · accepted (owner, 2026-12-09)

Level 2 is the target for apps with payments and personal data. `SECURITY_ASVS.md` tracks every
requirement chapter; a milestone is not closed while its rows are open without an owner-accepted exception.

## ADR-017 · Hosting and operations — 2026-12-09 · accepted (owner, 2026-12-09); provider still to choose

Everything runs as Docker containers: `web`, `api`, `postgres` (managed in production). Local
development with docker compose. Candidates: Azure (App Service/Container Apps + Azure Database for
PostgreSQL, natural for .NET), or a cheaper PaaS (Fly.io, Railway, Render) for the start.
Recommendation: begin on a low-cost PaaS with managed PostgreSQL and daily backups, keep the
containers portable. **Owner constraint (2026-12-09): no paid services without his explicit approval.** Development (M2–M5) costs nothing:
local docker compose, free GitHub Actions on a public repo. Production in M6 is evaluated free-tier-first
(free tiers change, so M6 re-checks current offers); if no free option fits the stack, the owner decides before
anything is paid. Nothing is purchased or subscribed to automatically.

## ADR-018 · Payments, background work, files — 2026-12-09 · accepted (owner, 2026-12-09)

- Payments: Stripe Checkout + Customer Portal (web only, resolves ADR-009 for now); webhook handler is idempotent.
- Scheduled and background jobs (catalog refresh, e-mails): in-process hosted services with a PostgreSQL-backed job table (Hangfire or Quartz); no message broker until needed.
- Catalog source adapters (Scento, Perfume Picks) are ported to C# with the same rules (on demand, rate-limited, cached, attributed).
- Python is introduced only for a measured need (for example recommendation experiments), as a separate container behind the API.
- E-mail: a transactional e-mail provider (provider TBD, M2).

## ADR-019 · Red Team / Blue Team security gate at every milestone — 2026-12-09 · accepted (owner, 2026-12-09)

**Context.** The owner wants every milestone to be attacked and hardened before it is closed.
**Decision.** Each milestone ends with the gate in `SECURITY_GATE.md`: a Red Team role attacks our own code and
local/staging only, a Blue Team role fixes, adds regression tests and detection, Red verifies. Critical and High
findings block the milestone. Automated layers (secret scan, CodeQL, dependency audit, later container scan and
architecture tests) run on every PR via `.github/workflows/security.yml`.
**Consequences.** Slightly slower milestones, much lower chance of shipping known holes. It lowers risk; it
cannot promise zero leaks, and reports say so.

## ADR-020 · Identity module builds on ASP.NET Core Identity, single project with enforced layers — 2026-12-09 · accepted

**Context.** ADR-014 asks for Domain / Application / Infrastructure layers per module. Identity is a generic subdomain: the
framework already provides password hashing, lockout, token providers and stores.
**Decision.** `Scentia.Identity` is one project with `Domain`, `Application`, `Infrastructure` and `Api` namespaces; layering is
enforced by architecture tests (M2 step 6) instead of project boundaries. Modules with real domain logic (Catalog, Billing) get
separate projects per layer. Data protection keys live in PostgreSQL (shared by instances); encrypting them at rest is an M6 item.

---

## F1 decisions (2027 roadmap)

ADR-021 to ADR-029 come from the F1 design (`docs/superpowers/specs/2026-12-18-f1-decisions-and-base-design.md`). All nine are
**accepted (owner, 2026-12-18)**. ADR-028 and ADR-029 change today's behaviour; each lands only with
its own phase design, tests and threat-model update.

## ADR-021 · New fragrance concept in v1 — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** The product could also suggest a new, not yet existing fragrance concept. `AGENTS.md` rule 3 forbids fabricated content shown as real.
**Decision.** No. v1 recommends real perfumes from the catalog only. Concepts are reconsidered in 2028.
**Consequences.** Keeps the catalog honest and the recommendation engine simple; no clearly-labelled generated content to build or moderate in 2027.

## ADR-022 · First country — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** Launch language, payment, tax, legal text and seller feeds depend on the first market.
**Decision.** Turkey first (tr and en UI already exist).
**Consequences.** KVKK is the primary privacy regime (GDPR duties stay as they are in `DATA_PRIVACY.md`); Turkish seller feeds and legal texts come first; other countries wait.

## ADR-023 · Referral versus direct sales — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** Scentia can earn through subscriptions and referral links, or sell perfumes itself.
**Decision.** Referral and subscription only. Direct sales are evaluated in 2028.
**Consequences.** No stock, shipping, returns or payment-of-goods duties in 2027; income depends on seller programmes and plan sales.

## ADR-024 · Languages — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** The web app has its own i18n layer with tr and en.
**Decision.** tr and en now (already decided and built); Arabic is the next language.
**Consequences.** Arabic needs right-to-left layout and `npm run check:i18n` coverage before release; no other language is planned for 2027.

## ADR-025 · Catalog data sources — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** Rule 4 of `AGENTS.md`: sources and licences are listed in `docs/INTEGRATIONS.md` before use; Perfume Picks stays disconnected until permission is confirmed.
**Decision.** Scento (only with written licence confirmation), our own editorial content, and permitted seller feeds.
**Consequences.** If the Scento confirmation is not obtained, the Scento adapter must be switched off and the catalog relies on editorial content and feeds. Each new feed is added to `INTEGRATIONS.md` first.

## ADR-026 · Community in v1 — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** User-written content (reviews, notes) is a moderation, privacy and abuse risk, and rule 3 forbids generated reviews.
**Decision.** Yes, in phase F5, with moderation (report, hide, audit trail through the admin area).
**Consequences.** New per-user data needs `IUserDataEraser` and `IUserDataExporter`, a `DATA_PRIVACY.md` update and its own Red/Blue gate report.

## ADR-027 · Name, team, budget and delivery — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** The roadmap needs a product name, a delivery target and a cost frame. ADR-017 already forbids paid services without approval.
**Decision.** Name Scentia; public launch target December 2027; the budget stays the owner's call, free tiers first.
**Consequences.** No paid service or live payment starts without explicit owner approval (rule 6); dates move rather than the budget.

## ADR-028 · Business model — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** Today anonymous visitors have a daily search cap (`Library:AnonymousDailySearches`, default 3) and free accounts have daily and monthly limits.
**Decision.** The catalog is public. A quota applies only to the personal finder and, later, AI search.
**Consequences.** **This changes today's behaviour: the anonymous search cap would be removed from catalog search.** Accepted as direction by the owner on 2026-12-18; it is applied only when its phase (F3 for ADR-028, F5 for ADR-029) ships it with its own design, tests and threat-model update. If confirmed, the per-address limits and global source budget (T22, T30) stay as abuse protection, and F3 builds the new quota rules with tests.

## ADR-029 · Two-step sign-in policy — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** Today two-step sign-in is mandatory for every account (`Security:TwoFactor:Required` defaults to true and Production refuses to start with it off, M5).
**Decision.** Required for admins; optional for users who have a passkey.
**Consequences.** **This changes today's behaviour: mandatory 2FA for everyone would end.** Accepted as direction by the owner on 2026-12-18; it is applied only when its phase (F3 for ADR-028, F5 for ADR-029) ships it with its own design, tests and threat-model update. Passkeys do not exist in the code yet; until they do and the owner confirms, nothing changes. Admin enforcement must be verified by a test before the user rule is relaxed, and `THREAT_MODEL.md` (T54-T58) must be updated in the same PR.

## ADR-030 · Visitor allowance: 3 searches a month per browser — 2026-12-18 · accepted (owner, 2026-12-18)

**Context.** A visitor without an account could search 3 times a day per address (about 90 a month), more than a Free
account (15 a month), so signing up lowered the allowance. Counting visitors per month by address was rejected: it would keep
a pseudonymous address hash for a month instead of two days, lock out everyone behind a shared address (mobile CGNAT, campus
networks) and is easy to bypass by changing networks.
**Decision.** Two layers for the personal finder (ADR-028): 3 searches per UTC calendar month per browser, counted in a
Data-Protection-protected cookie (`__Host-scentia-visitor`, month and count only, no server data), and the existing per-address
daily backstop with its default raised to 10. The cookie advances only after a successful search. Design:
`docs/superpowers/specs/2026-12-18-visitor-monthly-allowance-design.md`.
**Consequences.** Visitor < Free < Essential < Premium. Clearing cookies gives a new monthly allowance, bounded by the address
backstop and the global source budget (T22). The cookie is listed as essential; the lawyer review before launch confirms it.

## ADR-031 · Natural-language search: understand the question, never invent the answer — 2026-12-19 · accepted (owner, recommended settings)

**Context.** F8 lets a visitor type "something woody and warm for winter evenings, no vanilla" instead of picking notes. ADR-011 says search
uses our catalog and ranking, not an LLM, and that an LLM may return only for clearly labelled text, never for facts.
**Decision.** Natural language is only a way to *fill in the same structured query* the finder and catalog search already use (notes to
include, notes to avoid, family, season, audience, concentration, house). Results always come from our own catalog and ranking; the
text of a result is never written by a model. Step 1 (recommended): a rule-based parser with our own note, family and mood dictionaries in
English and Turkish, no outside service, no cost, no query text leaves Scentia. Step 2 (only with a separate owner approval of the cost and a
privacy line): an LLM may be asked to turn the sentence into the same structured query, never to name perfumes, never to answer; its output is
checked against the vocabulary and anything unknown is dropped. The page always shows what was understood, as chips the visitor can remove or change.
**Consequences.** ADR-011 stays true: no generated facts, no invented perfumes. A query that cannot be understood says so instead of guessing.
Step 2 is a paid service and a data flow to a third party, so it is off until the owner says yes (AGENTS.md rule 6).

## ADR-032 · Node.js: LTS releases only, one major everywhere — 2026-12-20 · accepted (owner asked for stable updates)

**Context.** CI used Node 20 (security.yml, end of life since 2026-04-30) and Node 22 (platform.yml, lighthouse.yml, Dockerfile; end of life 2027-04-30). Node 24 is a supported LTS (maintenance, end of life 2028-04-30); Node 26 became the active LTS on 2026-10-28 (dates from public release schedules, checked 2026-12-19). Odd-numbered releases (25) are never LTS.
**Decision.** Use LTS releases only, and the same major in CI, the Docker image, `engines` and `@types/node`. Now Node 24 everywhere. Move to Node 26 when Next.js, Playwright and the base image are confirmed on it and build, e2e and image scan pass.
**Consequences.** The Dockerfile, three workflows and `package.json` move together in one PR. Node 20 no longer runs anywhere. Dependabot PRs for Node majors that are not LTS stay closed.

