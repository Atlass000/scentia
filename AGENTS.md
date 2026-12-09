# AGENTS.md — working on Scentia

Instructions for AI coding agents (Claude, Codex, …) and humans. Read this before changing code.
Product context: `PROJECT_BRIEF.md`. Decisions so far: `docs/DECISIONS.md`.

## Repository layout

```
app/        Expo (React Native) app for iOS, Android, web — expo-router screens in app/app,
            logic in app/src (services/, hooks/, store/, components/, i18n/, constants/)
backend/    Firebase: functions/src (Cloud Functions, TypeScript), firestore/ (rules, indexes),
            storage/ (rules), test/rules (security rules tests)
admin/      Next.js (pages router) admin panel, behind AdminGate
docs/       Project docs. docs/superpowers/specs = designs, docs/superpowers/plans = plans
```

npm workspaces: run `npm install` once at the repo root.

## Commands

| What | Command |
|---|---|
| Typecheck everything | `npx tsc --noEmit -p app && npx tsc --noEmit -p backend && npx tsc --noEmit -p admin` |
| Backend unit tests | `npm test -w backend` |
| Security rules tests (needs Java + emulator download) | `npm run test:rules -w backend` |
| Run the app | `npm start -w app` |
| Admin panel | `npm run dev -w admin` (port 3001) |

CI (`.github/workflows/ci.yml`) runs all of the above on every PR. A PR is mergeable only when CI is green.

## Rules that must not be broken

1. **Server-only fields.** Clients never write `subscription`, `subscriptionExpiresAt`,
   `favoritesCount`, `searchCount`, `monthlySearchCount`, `dailySearchCount`, `monthKey`,
   `todayKey`, `stripeCustomerId`, `stripeSubscriptionId`, `referredBy`, `referralCode`.
   Those change only in Cloud Functions. The Firestore rules enforce this; a change that needs
   a client to write one of them is wrong — add or extend a Cloud Function instead.
2. **Every rules change comes with tests** in `backend/test/rules/` (allowed *and* denied cases).
3. **No fabricated content.** Never show generated reviews, ratings, quotes, prices or
   perfumes as if they were real. AI may write clearly-labelled descriptions only.
4. **Data sources.** Do not scrape Fragrantica or any site whose terms forbid it. Every catalog
   source and its licence is listed in `docs/INTEGRATIONS.md` (from phase 2) before use.
5. **Secrets** live in Firebase Secret Manager or local `.env*` files that are git-ignored.
   Never commit keys, service-account files or `google-services.json`.
6. **Callable functions** check `request.auth`, validate input with zod, and never trust ids
   sent by the client to decide whose data to touch — derive it from `request.auth.uid`.
7. **Personal data** follows `docs/DATA_PRIVACY.md`: new fields that hold personal data are
   added there in the same PR, including how they are deleted.

## Conventions

- TypeScript strict everywhere; no `any` in new code unless unavoidable (and commented).
- Pure logic goes in small Firebase-free modules with unit tests next to them
  (`*.test.ts`), e.g. `functions/src/referrals/eligibility.ts`, `functions/src/payments/plans.ts`.
- User-facing strings go through `t()` in `app/src/i18n` (Turkish and English at minimum).
- Note vocabulary: edit `backend/functions/src/catalog/notes.json`, copy it to
  `app/src/constants/notes.json` (a test checks they are identical). See `docs/GLOSSARY.md`.
- Catalog data is only ever what a source gave: missing fields stay missing (`catalog/merge.ts`).
- Source adapters must stay on-demand and rate-limited; check `docs/INTEGRATIONS.md` before
  adding calls. `npm run test:contract -w backend` hits the real services.
- Plan limits live in `backend/functions/src/utils/rateLimit.ts` (enforced) and are mirrored in
  `app/src/constants/planLimits.ts` (UI). Change both together.

## Git workflow

- `main` is always releasable. Work on a branch (`phase-N-topic` or `fix/…`), open a PR, merge
  when CI is green and the owner approved.
- Small commits with a clear message (`security: …`, `fix(app): …`, `docs: …`).
- Significant decisions get an entry in `docs/DECISIONS.md` in the same PR.

## Docs: write them when the work needs them

Only the docs listed in the phase table of `docs/DECISIONS.md` (ADR-006) exist. Add the next
one when its phase starts; keep each short and current rather than complete and stale.
