# M4 slice 2 design: favorites, search history, plan limits, data export

Status: proposed, waiting for the owner. Follows `2026-12-10-m4-slice1-catalog-design.md` (merged). Requirements: PRD F-02, F-06, F-07.

## Scope

In: signed-in users can save favorites, see their search history, are held to the Free plan limits (3 searches a day, 15 a month,
5 favorites), can download all their data and delete it. Out (later slices): paying for a bigger plan (Stripe, slice 3), referrals,
admin, e-mail reminders. Until slice 3 everybody is on Free.

## Modules and boundaries

- New module `Scentia.Library` (schema `library`): favorites, search history, daily usage counters. It never references Identity or
  Catalog. It learns the user from the session claim (`NameIdentifier`) and talks to other modules only through a tiny contracts
  project `Scentia.Contracts` (interfaces and records, no logic).
- `Scentia.Contracts` holds: `IFragranceLookup` (does this published fragrance id exist; implemented by Catalog),
  `IUserPlan` (which plan code a user has; Library ships a default "free" until the Subscription module exists),
  `IUserDataExporter` and `IUserDataEraser` (each module that keeps user data implements them).
- Account deletion in Identity calls every `IUserDataEraser`, then deletes the account; the export endpoint collects every
  `IUserDataExporter`. A new module that stores user data therefore cannot be forgotten: an architecture test lists the modules
  that hold a `user_id` column and requires an eraser for each.
- Architecture tests extended: Library layers, no references between modules (only to Contracts), every `/api/v1/me/*` endpoint
  requires a signed-in user and is rate limited.

## Data (schema `library`)

| Table | Columns |
|---|---|
| `favorites` | `user_id`, `fragrance_id`, `saved_at`; pk(user_id, fragrance_id). No foreign key across schemas; existence is checked when saving. |
| `search_history` | `id`, `user_id`, `note_ids` text[], `preference`, `result_ids` text[] (at most 10), `created_at`. Keeps the last 50 per user. |
| `usage_counters` | `user_id`, `day` (UTC date), `count`; pk(user_id, day). Monthly total = sum over the calendar month. |

Privacy: all three are personal data. They are added to `docs/DATA_PRIVACY.md` in the same change, with retention: history 12 months
(older rows are deleted when the user next searches, and by a daily job from M6), counters 13 months, favorites until removed.
Deleting the account removes all of it; the export returns all of it as JSON.

## Behaviour

- `GET /api/v1/me/favorites`, `PUT /api/v1/me/favorites/{id}`, `DELETE /api/v1/me/favorites/{id}`: PUT checks the id format and that the
  fragrance exists and is published, is idempotent, and answers 409 with a clear problem when the plan limit (5) is reached.
- `GET /api/v1/me/history`, `DELETE /api/v1/me/history` (clear all), `DELETE /api/v1/me/history/{id}`.
- `GET /api/v1/me/usage`: used and remaining today and this month, plan name.
- `GET /api/v1/me/export`: one JSON file with profile, favorites, history, usage; sent as a download with `no-store`.
- Search: the public search endpoint stays as it is. When the caller is signed in, the search is counted **only if it reaches the
  engine** (empty, invalid or rate-limited requests are free; a search that fails on our side is refunded), the result is stored in
  history, and the answer includes `remaining`. When the limit is used up the answer is 429 with a problem that says "daily" or
  "monthly" and when it resets. The count is incremented with one atomic SQL statement, so parallel requests cannot go over the limit.
- Plan limits live in one place (`PlanLimits` in Library, one table in the docs); the web only displays what the API returns.
- Web: account page gets "Favorites", "History", "Usage" and "Download my data"; fragrance pages and search results get a save
  button (signed in) or a "sign in to save" link; the finder shows remaining searches. All strings in EN and TR, axe-tested.

## Security and tests

- Authorization: every `/me` endpoint is scoped by the user id from the session, never from the URL or body. Tests: user A cannot
  read, change or delete user B's favorites or history, even by guessing ids; deleted accounts leave no rows in any table.
- Abuse: limit races (50 parallel searches against a limit of 3 give exactly 3 counted), huge ids, favorites spam, export size cap
  (favorites 500, history 50), CSRF (Origin check already covers non-GET), no personal data in logs.
- Red/Blue gate at the end with report `docs/security-gates/M4-slice2-library.md`; ASVS rows V2, V4, V8 updated with proof.

## Questions for the owner

1. **Anonymous visitors.** Today the finder works without an account (slice 1). Options: (a) keep it open with only the IP rate limit
   and count limits for signed-in users only; (b) give anonymous visitors 3 searches a day by IP, then ask them to register;
   (c) require an account for every search. Recommended: (b), because it protects the source quota and still lets people try the site.
2. **Plan numbers.** Keep Free = 3 a day, 15 a month, 5 favorites as in the old app? Recommended: yes for now, easy to change later.
3. **History retention.** 12 months, last 50 searches, OK?
4. **Download format.** One JSON file is enough for the legal export; add a readable PDF or CSV later if you want. Recommended: JSON only.
