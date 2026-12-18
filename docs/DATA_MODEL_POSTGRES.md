# Data model (PostgreSQL) — proposal

Status: approved by the owner (M1), 2026-12-09; finalized and migrated in M2. Replaces the Firestore
`DATABASE_SCHEMA.md` once the rebuild reaches parity. Types are indicative; EF Core migrations are
the source of truth. One schema per module; no foreign keys across schemas (reference by id,
integrity checked in the application).

## identity

| Table | Key columns |
|---|---|
| `users` | `id` uuid pk, `email` citext unique, `email_confirmed`, `display_name`, `language`, `created_at`, `deleted_at` |
| `credentials` | `user_id`, `password_hash` (Argon2id / Identity v3), `lockout_end`, `failed_count` |
| `external_logins` | `user_id`, `provider` (google/apple), `provider_key`, unique(provider, provider_key) |
| `roles`, `user_roles` | `admin` role replaces `admins/{uid}` |
| `sessions` / `audit_log` | session id hash, user agent, expiry; security events (sign-in, role change, delete) |

## catalog

> **As built (M4 slice 1, schema `catalog`, migration `InitialCatalog`).** Deviations from the plan below, decided while
> building: the house is stored as columns on `fragrances` (`house`, `house_slug`) instead of a `houses` table; the note
> vocabulary lives in code (`notes.json`, embedded) instead of a `notes` table, so `fragrance_notes.note_id` has no foreign key
> (a test checks every note id against the vocabulary); `perfumers` and `unmapped_notes` are `text[]` columns on `fragrances`.
> Unmapped notes **are** shown on the fragrance page as "Other notes", with the source's own name and no translation.
> Added: `source_cache` (key, catalog ids, expires at). Tables: `fragrances`, `fragrance_notes`, `accords`, `fragrance_sources`,
> `source_cache`. The plan follows for reference; later slices add the rest.

| Table | Key columns |
|---|---|
| `houses` | `id`, `name` unique, `slug` |
| `fragrances` | `id` (`house-slug--name-slug`, kept from the Firebase version), `house_id`, `name`, `year`, `concentration`, `gender`, `category`, `family`, `description`, `status` (published/hidden), `save_count`, `created_at`, `updated_at`, `refreshed_at` |
| `notes` | `id` (vocabulary id), `en`, `tr`, `family` — seeded from `notes.json` |
| `fragrance_notes` | `fragrance_id`, `note_id`, `tier` (top/heart/base/untiered), `position`; pk(fragrance_id, note_id), index on `note_id` (replaces `array-contains-any`) |
| `accords` | `fragrance_id`, `name`, `strength` |
| `perfumers`, `fragrance_perfumers` | many-to-many |
| `fragrance_sources` | `fragrance_id`, `source`, `source_id`, `url`, `attribution`, `license`, `fetched_at` |
| `unmapped_notes` | `fragrance_id`, `name` (not shown to users) |
| `source_cache` | `key` pk, `catalog_ids` uuid/text[], `expires_at` |

> F2 slice 1 (migration `CatalogModelV2`, expand step, nothing reads these yet): `brands`, `series`, `fragrances_v2`, `variants`, `offers` (empty until F7)
> and `provenance` (one row per sourced field). Design: `docs/superpowers/specs/2026-12-18-f2-data-model-v2-design.md`.
| `submissions` | `id`, `user_id`, `name`, `house`, `year`, `notes` jsonb, `url`, `comment`, `status`, `reviewed_by`, `reviewed_at`, `review_note`, `catalog_id` |

Search: `fragrance_notes` join grouped by fragrance with overlap score (exact tier match 3, same family 1, as in ADR-011).

## billing

> **As built (M4 slice 2, schema `library`, migration `InitialLibrary`):** `favorites`, `search_history` (note ids, preference and
> result ids as `text[]`, last 50 and 12 months), `usage_counters`, and `anonymous_usage` (hash key, day, count; two days). They
> live in the Library module, not in billing, and have no foreign keys across modules. `plans` and `subscriptions` arrive with
> slice 3; until then every user has the Free limits from configuration (`Library:*`).
>
> **As built (M4 slice 3, schema `billing`, migration `InitialBilling`):** `subscriptions` (`user_id` pk, `plan_code` essential/premium/none,
> `status`, `current_period_end`, `cancel_at_period_end`, Stripe ids, `last_event_at` for out-of-order events) and `stripe_events`
> (idempotency). There is no `plans` table: limits and Stripe price ids are configuration (`Billing:*`), prices live only in Stripe.

| Table | Key columns |
|---|---|
| `plans` | `code` (free/essential/premium), `daily_limit`, `monthly_limit`, `favorite_limit` — single source for limits |
| `subscriptions` | `user_id` unique, `plan_code`, `expires_at`, `stripe_customer_id`, `stripe_subscription_id`, `status` |
| `usage_counters` | `user_id`, `day`, `count`; monthly total derived — replaces `todayKey/monthKey` fields |
| `stripe_events` | `event_id` pk, `type`, `processed_at` (idempotency) |
| `favorites` | `user_id`, `fragrance_id`, `saved_at`; pk(user_id, fragrance_id) |
| `search_history` | `id`, `user_id`, `note_ids` text[], `preference`, `results` jsonb (≤ 10), `created_at` |

## admin

> **As built (M4 slice 5, schema `admin`, migration `InitialAdmin`):** one table, `actions` (id, at, admin_id, action, target_type, target_id, `detail` ≤ 2000 chars). It is
> append-only by design (the audit interface only has write and list). Admin rights live in Identity's role tables and come only from the `Admin:Emails` setting.

## referrals

> **As built (M4 slice 4, schema `referrals`, migration `InitialReferrals`):** `codes` (user_id pk, code unique 8 chars, `uses`, `reward_days_earned`), `redemptions`
> (redeemer_id pk, nullable `code_user_id`, `redeemed_at`, `rewarded_at` null while pending) and `grants` (user_id pk, plan, `ends_at`). Rewards are paid after the
> redeemer's first search. The older sketch below is superseded.

| Table | Key columns |
|---|---|
| `referral_codes` | `user_id` pk, `code` unique (random, 8 chars), `max_uses` 50, `reward_days` 30 |
| `referral_redemptions` | `redeemer_id` unique (one per account), `code_user_id`, `redeemed_at` |

## Carried over from Firebase

| Firestore | PostgreSQL |
|---|---|
| `catalog/*` | `catalog` schema tables above |
| `users/*` profile | `identity.users` + `billing.subscriptions` |
| favorites, searches | `billing.favorites`, `billing.search_history` (moved to a `library` module if it grows) |
| `referrals`, `stripeEvents`, `sourceCache`, `catalogSubmissions` | tables above |
| `analytics/*` | dropped; use a web analytics tool with consent |
| `admins/*` | `identity.user_roles` |

Data migration is needed only if the owner confirms real users or valuable catalog data exist;
the catalog can also be rebuilt by the source adapters.

## Personal data

Fields with personal data: `users.email`, `display_name`, `sessions`, `submissions.comment`, `search_history`,
Stripe ids. Each is listed in `DATA_PRIVACY.md` with its deletion path; account deletion removes or anonymizes
them in one transaction. Backups follow a defined retention (to set in M6).

> F4 slice 1 (migration `TasteProfile`, schema `library`): `taste_profiles` (user id pk, liked notes, avoided notes, liked families, strength, seasons, quiz answers, updated at). Paid plans only (`Library:TasteProfilePlans`).
