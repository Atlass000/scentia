# Phase 1 — Security & cleanup: implementation plan

Design: `docs/superpowers/specs/2026-11-25-phase-1-security-design.md` (approved 2026-11-25).
Branch: `phase-1-security`. One commit per task.

1. **Rules test harness** — `backend/`: add `@firebase/rules-unit-testing`, `firebase-tools`,
   `jest`, `ts-jest`; `npm run test:rules` runs jest inside `firebase emulators:exec --only firestore`.
   Write failing tests first (TDD) for every rule in the design.
2. **Firestore rules** — rewrite `backend/firestore/firestore.rules`: field allow-lists on
   `users` create/update, locked `referrals` update, validated `analytics` create,
   size-bounded `favorites`/`searches`. Make the tests from step 1 pass.
3. **Counters & referrals server-side** — `users/triggers.ts`: counter triggers on
   favorites/searches create/delete. New `referrals/applyReferralCode.ts` callable (transaction,
   7-day window, one use per account, not own code, uses < maxUses). Unit-test the pure
   eligibility logic with jest. Remove client `increment`s; client `applyReferralCode` calls the function.
4. **Stripe** — `cancelSubscription` uses stored `stripeSubscriptionId`; `createSubscription`
   validates `priceId` against env; webhook idempotency via `stripeEvents/{id}` and handles
   `customer.subscription.updated`. Plan mapping extracted to a pure, tested function.
5. **Admin gate** — `admin/src/components/AdminGate.tsx` (Google sign-in → `admins/{uid}` check),
   applied in `_app.tsx`.
6. **App fixes** — drop `reviews` from AI prompt/schema/types/UI (empty state instead);
   current Claude model; consistent plan limits server + client (free 3/day·15/mo,
   essential 10/day·100/mo, premium 100/day·∞); add `expo-localization`.
7. **Docs & repo hygiene** — PROJECT_BRIEF.md, CLAUDE.md, AGENTS.md, docs/DECISIONS.md,
   docs/SECURITY_MODEL.md, docs/DATA_PRIVACY.md; narrow `.gitignore` secret patterns.
8. **Verify & ship** — `tsc --noEmit` for backend, app, admin; all tests green; push branch,
   open PR; convert local `SCENTIA_FINAL` folder into a git checkout of the repo.
