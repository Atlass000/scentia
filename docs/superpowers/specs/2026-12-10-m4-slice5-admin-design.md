# M4 slice 5 design: admin area (catalog, users, subscriptions, audit)

Status: proposed, waiting for the owner. Follows `2026-12-10-m4-slice4-referrals-design.md` (merged). Requirements: PRD F-11. Owner's brief: orderly, secure, healthy.

## Scope

In: an admin area at `/admin` in the web app, backed by `/api/v1/admin/*`: dashboard with counts and system health, catalog (search, view, hide/unhide, edit), users
(search, view, lock/unlock, force sign-out), subscriptions overview, read-only audit trail of admin actions.
Out: fragrance suggestion queue (F-10, its user side does not exist yet; own slice later), granting or removing the admin role from the UI,
impersonating users, deleting users (users delete themselves), editing prices or plans, two-factor sign-in (see question 4).

## Who is an admin (smallest possible attack surface)

- ASP.NET Identity role `Admin`. **The only way to become admin is configuration**: `Admin:Emails` (a list). On startup, after migrations, the API gives the role to
  confirmed accounts with those addresses and removes it from everyone else. No endpoint, no screen and no database edit by a user can create an admin;
  removing an address and restarting revokes it.
- Policy `admin`: signed in, role claim present, and the role is re-checked in the database on every admin request (so revoking works at once, not at cookie expiry).
- Sensitive actions (lock, unlock, force sign-out) need the admin's password again in the request body.
- Every admin endpoint: policy `admin`, rate limit "admin" (60 a minute), `Cache-Control: no-store`, Origin check (already global). Architecture tests: every `/api/v1/admin/*`
  endpoint carries the admin policy and a rate limit, and nothing outside `/api/v1/admin` uses it.

## Module `Scentia.Admin` (schema `admin`)

- References only `Scentia.Contracts`. It composes small interfaces that the other modules implement (nothing reaches into their tables):
  `ICatalogAdmin` (Catalog: search incl. hidden, get, set status, update fields), `IUserAdmin` (Identity: search, get, lock, unlock, revoke sessions, apply admin list),
  `IBillingStats` and `IUserPlanView` (Billing: counts per plan and status, one user's plan), `IReferralView` (Referrals: one user's referral state).
- One table of its own: `admin.actions` (id, at, admin_id, action, target_type, target_id, detail). Append-only: the code has no update or delete,
  and an architecture test checks that. `detail` holds field names and old/new values for catalog edits, never passwords or tokens.
- Audited actions: every change, and every *view of a single user* (admins see e-mail addresses, so looking is recorded). Admin sign-in is already in the identity audit log.
- Erasure: admin actions mention users by id only. When a user deletes their account their id stays in old audit rows (legal basis: security and accountability); the user's data export lists nothing about admin views of them.

## Endpoints (all under `/api/v1/admin`)

- `GET /dashboard`: users (total, confirmed, locked), fragrances (published, hidden), subscriptions by plan and status, referral grants running; system health: database reachable, migrations applied per module, API version, time.
- `GET /fragrances?query=&status=&page=`, `GET /fragrances/{id}`, `POST /fragrances/{id}/hide`, `POST /fragrances/{id}/unhide`, `PATCH /fragrances/{id}`:
  editable fields are name, house, year, concentration, gender, category, family, description, with the same length caps and vocabulary rules as source data; unknown fields are rejected; id and sources cannot change.
- `GET /users?query=&page=` (search by e-mail prefix or id), `GET /users/{id}` (created, confirmed, locked, plan, subscription status, referral state, no IP, no hashes),
  `POST /users/{id}/lock`, `POST /users/{id}/unlock`, `POST /users/{id}/sign-out` (new security stamp). An admin cannot lock or sign out themselves or another admin.
- `GET /audit?page=`: the admin action list, newest first.
- Pages of 25, hard cap, query length capped, no raw SQL, all values parameterised.

## Web (`/admin`, same app, English and Turkish texts)

Dashboard, Catalog (search, list, detail with edit form and hide/unhide), Users (search, detail with lock/unlock/sign-out and a password box), Audit. The layout shows
"Admin" clearly, uses `noindex` and is not in the sitemap; the pages ask the API who you are and show "not allowed" (no hint of what exists) to everyone else.
Keyboard and screen reader friendly like the rest (axe tests included). The old `admin/` Next app stays frozen and is not used.

## Tests and gate

Unit: field validation. API: signed-out 401, normal user 403 on every admin endpoint (a test walks the endpoint list), role revoked mid-session loses access at once, admin list
applied and removed on startup, hide/unhide changes what visitors see, edit validation and audit rows, user search and lock (a locked user cannot sign in; sessions end),
cannot lock admins or self, password re-entry required, paging caps, injection strings, rate limit, no-store, architecture tests. Red/Blue report
`docs/security-gates/M4-slice5-admin.md`.

## Questions for the owner

1. Admin only through the `Admin:Emails` setting (no way to grant it from the screen)? You set your own address when we configure hosting in M6; local tests use a fake one.
2. Leave the fragrance suggestion queue (F-10) for its own later slice, because the user-facing "suggest a fragrance" part does not exist yet?
3. Require the admin's password again for lock, unlock and sign-out (not for hide/unhide and catalog edits, which can be undone)?
4. Two-factor sign-in (authenticator app) for admins: build it as its own small slice before launch (recommended, M5), or now inside this slice? Until then the admin area is protected by password, role check, re-entry and audit.
