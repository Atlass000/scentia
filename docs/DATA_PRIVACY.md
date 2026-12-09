# Data privacy (KVKK / GDPR) — draft

What personal data Scentia handles, why, where it lives and how it is deleted.
Status: phase-1 draft. Must be reviewed (ideally by a lawyer) before launch (phase 7).
Not legal advice.

## Data inventory

| Data | Where | Why | Source | Deleted when |
|---|---|---|---|---|
| Email, display name, photo URL | Firebase Auth, `users/{uid}` | Account, sign-in | user / Google / Apple | account deletion |
| Language, preferences | `users/{uid}` | Personalisation | user | account deletion |
| Push token, push enabled | `users/{uid}` | Notifications | device | user disables push, account deletion |
| Favorites | `users/{uid}/favorites` | Core feature | user | user removes it, account deletion |
| Search history (chosen notes, results) | `users/{uid}/searches` | History feature | user | account deletion |
| Plan, expiry, usage counters | `users/{uid}` | Billing, fair use | server | account deletion |
| Stripe customer/subscription id | `users/{uid}` | Billing | server | account deletion (Stripe keeps its own records) |
| Referral code / who referred whom | `referrals/{uid}`, `users/{uid}` | Rewards | server | account deletion |
| Analytics events | `analytics/*` | Product metrics | app | retention to be defined (phase 7) |
| Fragrance suggestions (uid, comment) | `catalogSubmissions/*` | Grow the catalog | user | account deletion: pending ones deleted, reviewed ones lose `uid` and `comment` |

We do **not** collect phone numbers, precise location, or payment card data (Stripe handles cards).

## Processors and transfers

| Processor | Data | Note |
|---|---|---|
| Google Firebase (Auth, Firestore, Functions) | all of the above | region `us-central1` → transfer outside Turkey/EU; must be disclosed |
| Stripe | email, payment data | only for paying users |
| Scento, Perfume Picks | chosen note names of a search (no name, email or id) when our catalog is thin | fragrance data, see `INTEGRATIONS.md` |
| Expo push service | push token | |

## Rights and how we honour them

- **Access / export:** to build (phase 7) — export of `users/{uid}` and subcollections.
- **Erasure:** deleting the Firebase Auth account triggers `onUserDeleted`, which recursively
  deletes `users/{uid}` (with favorites and searches) and `referrals/{uid}`, deletes pending
  `catalogSubmissions` and unlinks reviewed ones. An in-app
  "delete my account" button is required by the App Store and is planned for phase 7.
- **Correction:** users edit their profile fields in the app.

## To do before launch

- [ ] Privacy policy and KVKK disclosure text (aydınlatma metni) in Turkish and English, linked in the app and store listings
- [ ] Explicit consent where needed (analytics, marketing push)
- [ ] Check whether VERBİS registration applies
- [ ] Define analytics retention; consider moving Firestore to an EU region for EU users
- [ ] In-app account deletion and data export
