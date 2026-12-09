# Security model

Who can do what in Scentia, and where it is enforced. Includes the auth model.
Last reviewed: 2026-11-25 (phase 1).

## Actors

| Actor | How identified | Can |
|---|---|---|
| Visitor | not signed in | Nothing in Firestore (public catalog pages arrive in phase 6) |
| User | Firebase Auth uid | Own profile fields, own favorites/searches, own referral code, read catalog |
| Admin | uid with `admins/{uid}.role == 'admin'` | Read/write users, catalog, analytics via the admin panel |
| Server | Cloud Functions (Admin SDK) | Everything; bypasses rules — so every function does its own auth checks |

Admins are added only from the Firebase console or Admin SDK (`admins/*` is not client-writable).

## Authentication

- Providers today: email + password, Google, Apple. Planned (phase 4): email link, Facebook;
  no SMS (ADR-005).
- Admin panel: Google sign-in, then `AdminGate` checks `admins/{uid}`; fails closed.
- Planned (phase 4): Firebase App Check on Firestore and callable functions.

## Trust boundary: what a client may write

Firestore rules (`backend/firestore/firestore.rules`) are the boundary. Tests:
`backend/test/rules/firestore.rules.test.ts`.

| Path | Client may | Notes |
|---|---|---|
| `users/{uid}` create | only own; exactly `subscription='free'`, counters 0, no extra fields | `createdAt` must be the server time |
| `users/{uid}` update | only `displayName, photoURL, language, preferences, expoPushToken, pushEnabled, pushRegisteredAt` | length/type checks |
| `users/{uid}` delete | no | account deletion runs `onUserDeleted` |
| `users/{uid}/favorites` | owner; needs `name` + `house` | |
| `users/{uid}/searches` | owner create/read/delete; `uid` must match; ≤ 10 results | |
| `referrals/{uid}` | read own only; no create or update | created by `getMyReferral`, redeemed by `applyReferralCode` |
| `analytics/*` | create own small events | read admin-only |
| `admins/*` | read own | never write |
| `catalog/*` | read `published` records (also signed out, for the web) | write admin-only; Cloud Functions write records |
| `catalogSubmissions/*` | create own `pending` suggestion (validated shape); read own | admins review via `reviewSubmission` |
| `sourceCache/*` | nothing | server-only |
| `stripeEvents/*` | nothing | server-only |

**Server-only fields** on `users/{uid}`: `subscription, subscriptionExpiresAt, favoritesCount,
searchCount, monthlySearchCount, dailySearchCount, monthKey, todayKey, stripeCustomerId,
stripeSubscriptionId, referredBy, referralCode`.

## Cloud Functions

| Function | Auth | Key checks |
|---|---|---|
| `searchFragrances` | signed in | plan limits in a transaction (`rateLimit.ts`), zod input, note ids checked against the vocabulary; ≤ 6 outbound source calls |
| `reviewSubmission` | admin (`admins/{uid}`) | only `pending` submissions; normalizes before writing the catalog |
| `refreshCatalog` | scheduled | re-reads only records we already hold |
| `getMyReferral` | signed in | creates the caller's random, unique code on first use; returns own stats only |
| `applyReferralCode` | signed in | one transaction: not own code, first and only use, account < 7 days, `uses < maxUses` |
| `createSubscription` | signed in | `priceId` must be one of the three configured prices |
| `cancelSubscription` | signed in | cancels the subscription id stored on the caller's own doc only |
| `getSubscriptionStatus` | signed in | reads own doc only |
| `stripeWebhook` | Stripe signature | idempotent per event id (`stripeEvents/{id}`); unknown prices never grant a plan |
| `onNewFavorite` / `onFavoriteRemoved` | trigger | maintain `favoritesCount`, catalog `saveCount` |
| `onUserDeleted` | trigger | recursive delete of the user's data |
| `sendManualPush` | admin (`admins/{uid}.role == 'admin'`) | zod input, ≤ 200 target uids |
| weekly / re-engagement push | scheduled | weekly push pages through all opted-in users |

## Secrets

- Server secrets: Firebase Secret Manager (`STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`).
  `ANTHROPIC_API_KEY` is no longer used (phase 2) and can be deleted from Secret Manager. Non-secret config: `backend/.env` (template `backend/.env.example`).
- Client config (`EXPO_PUBLIC_*`, `NEXT_PUBLIC_*`) is public by design; security never
  depends on hiding it.
- Never committed: `.env*`, `google-services.json`, `GoogleService-Info.plist`, service-account
  keys, signing keys (`.gitignore`).

## Fixed in phase 1

| Issue | Fix |
|---|---|
| Users could set their own `subscription`/expiry/counters | field allow-list on update; strict create |
| Referral flow granted Premium from the client; anyone could edit any referral | `applyReferralCode` callable; referrals not client-updatable |
| `cancelSubscription` cancelled any subscription id sent by the client (IDOR) | id read from caller's doc |
| `createSubscription` accepted any price id | allow-list |
| Webhook mapped unknown prices to Premium, not idempotent | pure mapping + `stripeEvents` |
| Admin panel had no access control | `AdminGate` |
| Account deletion cleanup never ran (non-existent trigger) | v1 `auth.user().onDelete` + `recursiveDelete` |

## Fixed in M0 (2026-12-09)

| Issue | Fix |
|---|---|
| Referral codes derived from the uid (guessable); every signed-in user could read every referral | random server-created codes (`getMyReferral`); referrals readable by owner/admin only |
| `sendManualPush` accepted any `admins/{uid}` doc and unvalidated input | shared `assertAdmin` (role check) + zod |
| Weekly push stopped at 500 users | paged |
| A failed search still consumed quota | `refundUsage` |

## Known gaps (tracked)

- App Check not enabled (phase 4).
- Callable functions have per-user limits only where plans apply; add per-IP/abuse limits with App Check.
- Admin role is a Firestore document; consider custom claims if the team grows.
- Dependency audit (`npm audit`) shows advisories in transitive dev dependencies; review before launch.
