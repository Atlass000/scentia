# Product requirements (web)

Owner: Atlas. Status: approved by the owner (M1), 2026-12-09. Builds on `PROJECT_BRIEF.md`
(vision, personas, anti-goals stay valid). Scope change: **web only**; native apps later.

## Goals

1. A visitor can find real perfumes by notes/accords without signing up (browse + limited search).
2. A user with an account keeps favorites and search history and gets more searches with a paid plan.
3. The team can run the catalog and users from an admin area.
4. The product is secure (ASVS L2), privacy-compliant (KVKK/GDPR) and operable by one developer plus AI agents.

## Functional requirements

IDs are stable; each gets acceptance criteria in the feature's spec when it is built.

| ID | Requirement | Priority |
|---|---|---|
| F-01 | Sign up and sign in: e-mail + password, Google, Apple; e-mail verification; password reset | Must |
| F-02 | Account page: profile, language (TR/EN), delete account, export my data | Must |
| F-03 | Finder: pick notes and preference (niche/designer/both) → ranked real perfumes | Must |
| F-04 | Fragrance page: notes pyramid, accords, source attribution, "where to buy" links; no invented reviews/prices | Must |
| F-05 | Public, indexable fragrance pages (SEO) | Must |
| F-06 | Favorites (plan limit) and search history | Must |
| F-07 | Plans: Free 3/day · 15/month · 5 favorites; Essential 10/day · 100/month; Premium 100/day (ADR-008) | Must |
| F-08 | Subscription checkout, cancel, status via Stripe | Must |
| F-09 | Referral code: 30 days Premium for both sides, one use per new account, max 50 uses | Should |
| F-10 | Suggest a missing fragrance; admin review queue | Should |
| F-11 | Admin: catalog (hide/unhide, edit), users, submissions, subscriptions overview | Must |
| F-12 | Catalog: on-demand enrichment from licensed sources, weekly refresh, attribution | Must |
| F-13 | Transactional e-mails (verification, reset, receipt) | Must |
| F-14 | Community ratings and reviews written by real users | Later (phase 5) |
| F-15 | Recommendation engine beyond note overlap (accords, intensity, season) | Later (phase 3) |

## Non-functional requirements

| Area | Target |
|---|---|
| Security | OWASP ASVS L2 (`SECURITY_ASVS.md`), OWASP Top 10 reviewed per milestone |
| Performance | p95 search < 800 ms from cache/catalog; fragrance page LCP < 2.5 s on 4G |
| Availability | 99.5% monthly at launch; daily backups, restore tested before launch |
| Privacy | KVKK/GDPR: data inventory, erasure, export, consent, retention (`DATA_PRIVACY.md`) |
| Accessibility | WCAG 2.2 AA for public pages and account flows |
| Languages | Turkish and English, strings never hard-coded |
| Operability | One-command local setup (docker compose), CI on every PR, structured logs, error tracking, health checks |
| Cost | **Zero spend unless the owner approves it explicitly.** Free tiers first; any paid service needs a written owner OK (ADR-017) |

## Out of scope for now

Native iOS/Android apps, push notifications, SMS sign-in, selling products, live prices, social features.

## Open questions for the owner

1. Is the Firebase version live with real users? (changes whether data migration is needed)
2. Launch countries/languages (assumed: Turkey + global English).
3. Does a paid plan stay at launch? (assumed yes, web Stripe)
4. Production hosting: free tier or paid? (decided before M6; owner pays nothing without approval).
