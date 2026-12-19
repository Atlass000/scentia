# Database schema (Firestore)

> **History.** This file describes the Firebase/Firestore version, which was removed (see `LEGACY.md`). The current schema is in `DATA_MODEL_POSTGRES.md` and the EF Core migrations.

Collections, fields, who writes them and how they are queried. Includes the domain model.
Security rules: `backend/firestore/firestore.rules` (explained in `SECURITY_MODEL.md`).
Last updated: 2026-11-25 (phase 2).

## Domain in one paragraph

A **fragrance** has a **house**, an optional year/concentration/family/perfumers, and a **note
pyramid** (top, heart, base, or untiered when the source does not say). Notes are identified by
ids from our **note vocabulary** (`notes.json`, see `GLOSSARY.md`), so "Agarwood" and "Oud" are
the same note. Every catalog record lists the **sources** it came from. A **user** has a profile,
favorites, search history and optionally a subscription. Users may **suggest** missing
fragrances; admins review them.

## `catalog/{id}` — real fragrances

`id` = `<house-slug>--<name-slug>` (`tom-ford--oud-wood`), from `catalogIdFor()` in
`backend/functions/src/catalog/normalize.ts`. The same fragrance from two sources gets the same
id and is merged.

| Field | Type | Notes |
|---|---|---|
| `name`, `house` | string | house canonicalized (`MFK` → `Maison Francis Kurkdjian`), leading house removed from name |
| `year`, `concentration`, `gender`, `category`, `family` | optional | only if a source gives them; never guessed |
| `perfumers` | string[] | |
| `notes` | `{ top, heart, base, untiered }` of note ids | the richer source's pyramid wins as a whole |
| `noteIds` | string[] | all note ids, pyramid order — used by `array-contains-any` |
| `unmappedNotes` | string[] | source note names not in the vocabulary yet (not shown to users) |
| `accords` | `{ name, strength? }[]` | |
| `description` | optional string | the source's own text only |
| `sources` | `{ source, sourceId, url?, attribution, license, fetchedAt }[]` | shown to users as attribution |
| `status` | `'published' \| 'hidden'` | hidden records are excluded from search and from public reads |
| `saveCount` | number | incremented by `onNewFavorite` |
| `createdAt`, `updatedAt`, `refreshedAt` | timestamp | server-set; `refreshedAt` drives the weekly refresh |

Written by: `searchFragrances` (from sources), `refreshCatalog`, `reviewSubmission` (Cloud
Functions); admins may change `status`. Read: anyone, for `published` records.

Known limitation: concentrations are not split into separate records unless the source's name
differs ("Oud Wood" vs "Oud Wood Intense" are separate; an EDT and EDP sold under one name merge).

## `catalogSubmissions/{autoId}` — "missing fragrance" suggestions

`uid, name, house, year?, notes? {top, heart, base}, url?, comment?, status ('pending' |
'approved' | 'rejected'), createdAt`; after review: `reviewedBy, reviewedAt, reviewNote?, catalogId?`.
Created by users (rules validate shape), reviewed via `reviewSubmission` (admin).

## `sourceCache/{sha256(key)}` — server only

`key` (e.g. `scento:notes:oud|rose`), `ids` (catalog ids the source returned), `expiresAt` (7 days).
Prevents asking a source the same question twice in a week.

## `users/{uid}`

Profile and plan; see `SECURITY_MODEL.md` for which fields the client may write.
`uid, email, displayName, photoURL?, language?, preferences?, createdAt, subscription,
subscriptionExpiresAt?, favoritesCount, searchCount, monthKey, monthlySearchCount, todayKey,
dailySearchCount, stripeCustomerId?, stripeSubscriptionId?, referredBy?, referralCode?,
expoPushToken?, pushEnabled?, pushRegisteredAt?`

### `users/{uid}/favorites/{catalogId}`

Snapshot of the catalog record + `catalogId` + `savedAt`. The document id is the catalog id, so a
fragrance can only be saved once. **Legacy** favorites (saved by the AI version) have random ids,
no `catalogId`, and the old fields (`topNotes`, `heartNotes`, `baseNotes`, …); the app shows them
as "from an earlier version" (see `MIGRATION_STRATEGY.md`).

### `users/{uid}/searches/{autoId}`

`uid, params { noteIds, preference }, results [{ id, name, house, score }] (≤ 10), createdAt`.

## Other collections

| Collection | Purpose |
|---|---|
| `referrals/{uid}` | referral code and usage (`applyReferralCode`) |
| `admins/{uid}` | `{ role: 'admin' }`, console-managed |
| `analytics/{autoId}` | small client events |
| `stripeEvents/{eventId}` | processed Stripe webhook ids (idempotency) |

## Indexes (`backend/firestore/firestore.indexes.json`)

`catalog (status ASC, saveCount DESC)` for popular fragrances;
`catalogSubmissions (status ASC, createdAt DESC)` for the admin queue; favorites/searches by date.
`noteIds array-contains-any` and `refreshedAt <` use single-field indexes.
