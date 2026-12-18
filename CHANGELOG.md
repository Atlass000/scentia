# Changelog

All notable changes are recorded here. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Versioning: [Semantic Versioning](https://semver.org/) (see "Versioning" in `docs/DEVELOPMENT.md`).

## [Unreleased]

### Added
- GitHub automation: zizmor and actionlint for workflows, CodeQL for Actions with `security-extended`, Trivy config scan, PR labeler, release-note categories, Dependabot for compose files with cooldown and labels, `CONTRIBUTING.md`, `docs/GITHUB_AUTOMATION.md`; every action pinned to a commit SHA and checkout without stored credentials.
- ADR-021 to ADR-029 (2027 roadmap proposals, waiting for owner confirmation) in `docs/DECISIONS.md`.
- `docs/security-gates/F1-base.md`, STRIDE review F1 in `docs/THREAT_MODEL.md`, staging and restore-drill sections in `docs/RUNBOOK.md`.

## [1.0.0] - 2026-12-18

State of the project at the end of M6, the recommendation work and the payment abstraction. Nothing is deployed to a real server yet.

### Added
- Rebuild on ASP.NET Core (.NET 10) modular monolith with PostgreSQL and a Next.js web app, replacing the Expo/Firebase code (ADR-013 to ADR-020; legacy code removed, see `docs/LEGACY.md`).
- Identity: registration with e-mail confirmation, sign-in with cookie session, lockout, password reset and change, account deletion and data export, audit log, mandatory two-step sign-in (TOTP and recovery codes), 18+ declaration, marketing opt-in with one-click unsubscribe, breached-password check, Turnstile human check at sign-up.
- Catalog: search and fragrance pages from Scento on demand, filters, similar fragrances.
- Library: favorites, search history, plan limits, anonymous daily allowance.
- Recommendations: ranking v2 with avoid notes and a "For you" list.
- Billing: Stripe Checkout and Customer Portal in test mode behind a payment provider abstraction; idempotent signed webhooks.
- Referrals: invite codes and Premium rewards.
- Admin area: catalog edit/hide, user view and lock, append-only audit trail.
- Web: own i18n layer (en, tr), design system, nonce-based CSP, Playwright and axe checks.
- Production files in `infra/prod/` (Caddy, compose, deploy, backup, restore test), retention job, database key encryption, trusted-proxy handling, startup check of production settings.
- CI: build and tests, CodeQL, gitleaks, dependency audit, Trivy image scan, architecture tests.
- Red/Blue gate reports for M2 to M6 and the recommendation and hardening slices in `docs/security-gates/`.

### Security
- ASVS Level 2 tracked in `docs/SECURITY_ASVS.md`; threat model in `docs/THREAT_MODEL.md`.

### Known limits
- Real server, domain, HTTPS, real mail provider and the restore rehearsal are pending (`docs/security-gates/M6-infra.md`).
- Live Stripe stays off; no independent penetration test yet (planned M7).
