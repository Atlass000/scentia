<p align="center">
  <img src="assets/logos/logo-horizontal-light.png" alt="Scentia" width="360">
</p>

<p align="center"><b>Fragrance discovery: pick the notes you love and get real perfumes that contain them.</b></p>

Scentia is a web product: a **Next.js** front end (`apps/web`) and an **ASP.NET Core** API (`apps/api`) on **PostgreSQL**,
built as a modular monolith with Clean Architecture and checked against OWASP ASVS Level 2.

## Features
- **Fragrance finder.** Choose notes and filters; every result is a real fragrance from a credited, linked source. Nothing is generated.
- **Library.** Favorites, search history and JSON export, with plan-based limits.
- **Plans.** Free, Essential and Premium via Stripe (test mode until launch), with referral rewards.
- **Accounts.** E-mail confirmation, mandatory two-step sign-in (TOTP), lockout, password reset, account deletion.
- **Admin.** Users, plans and an append-only audit log, behind a role from configuration and two-step sign-in.
- **Compliance.** 18+ sign-up, cookie consent, renewal terms at checkout, marketing opt-in with one-click unsubscribe.

## Repository structure
```
apps/api/   ASP.NET Core modular monolith (Identity, Catalog, Library, Billing, Referrals, Admin)
apps/web/   Next.js + TypeScript + Tailwind (English and Turkish)
infra/      Local PostgreSQL and mail catcher (docker compose)
docs/       PRD, architecture, ASVS, threat model, security-gate reports
```

## Getting started
See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md). Configuration: [docs/ENVIRONMENT.md](docs/ENVIRONMENT.md).
Security: [SECURITY.md](SECURITY.md) and [docs/SECURITY_GATE.md](docs/SECURITY_GATE.md).

The first Expo/Firebase version was removed; see [docs/LEGACY.md](docs/LEGACY.md).
