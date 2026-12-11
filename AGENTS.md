# AGENTS.md — working on Scentia

Instructions for AI coding agents (Claude, Codex, …) and humans. Read this before changing code.
Product context: `docs/PRD.md`. Architecture: `docs/SYSTEM_ARCHITECTURE.md`. Decisions: `docs/DECISIONS.md`.

## Repository layout

```
apps/api/   ASP.NET Core (.NET 10) modular monolith. One module per folder in src/ (Identity, Catalog,
            Library, Billing, Referrals, Admin), each with Domain/Application/Infrastructure/Api,
            its own DbContext and PostgreSQL schema. Modules reference only Scentia.Contracts.
apps/web/   Next.js 16 + TypeScript + Tailwind web app (own i18n layer, Playwright + axe e2e)
infra/      docker-compose for local PostgreSQL and mail catcher
docs/       Requirements, architecture, security (ASVS L2, threat model, Red/Blue gate reports)
```

The old Expo/Firebase code was removed after the rebuild (see `docs/LEGACY.md`).

## Commands

See `docs/DEVELOPMENT.md`. Before pushing:

```
cd apps/api && dotnet build -c Release && dotnet test -c Release
cd apps/web && npm run lint && npx tsc --noEmit && npm run check:i18n && npm run build
```

CI (`platform.yml`, `security.yml`) runs these plus CodeQL, gitleaks, dependency audit and image scans.
A PR is mergeable only when the required checks are green and the owner approved.

## Rules that must not be broken

1. Every endpoint is authenticated and authorised unless it is deliberately public; every `/api/v1/me*`
   endpoint requires a signed-in user and is rate limited. Derive the user from the session, never from input.
2. Modules reference only `Scentia.Contracts`; architecture tests enforce it. Every module that stores
   per-user data implements `IUserDataEraser` and `IUserDataExporter`.
3. No fabricated content: no generated reviews, ratings, quotes, prices or perfumes shown as real.
4. Data sources: do not scrape sites whose terms forbid it. Sources and licences are listed in
   `docs/INTEGRATIONS.md` before use. Perfume Picks stays disconnected until permission is confirmed.
5. Secrets never go in git. Production settings are checked at startup (`ProductionSettingsCheck`).
6. No paid service and no live payment without the owner's explicit approval (Stripe test mode only).
7. Personal data follows `docs/DATA_PRIVACY.md`; update it in the same PR as the new field.
8. Each milestone/slice ends with a Red/Blue security gate report in `docs/security-gates/`.

## Conventions

- Strict TypeScript, no `any`. User-facing strings go through the web i18n layer (en + tr, `npm run check:i18n`).
- Tests next to the code they cover; new endpoints get allowed and denied cases.
- Write a short design in `docs/superpowers/specs/` before a feature.

## Git workflow

- `main` is protected: work on a branch, open a PR, merge when CI is green and the owner approved.
- Small commits with a clear message; significant decisions get an ADR in `docs/DECISIONS.md`.
