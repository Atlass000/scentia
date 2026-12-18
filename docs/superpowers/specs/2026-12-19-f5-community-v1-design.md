# F5: Community v1 (design)

Status: approved by owner 2026-12-19. Answers: 1 ratings and reviews for every confirmed account; 2 the first 3 reviews of an account are held, then publish at once; 3 a separate unique nickname (changeable once a month); 4 public collections are in v1; 5 the owner moderates at first.
Phase: F5 of the 2027 roadmap. Builds on F2 (v2 catalog), F3 (public pages) and F4 (taste profile). Rules: `AGENTS.md` rules 1, 2, 3 and 7.

## Goal
Signed-in users can say what they think about a fragrance (a rating and a short review) and can group fragrances into collections, with enough moderation and abuse protection that the content can be public. Everything shown is written by real users; nothing is generated or seeded (AGENTS.md rule 3).

## Scope

### 1. Ratings
- One rating per user per fragrance, 1 to 5 whole stars, changeable and removable.
- Public summary per fragrance: average and count. Below 5 ratings the page shows "not enough ratings yet" and no average (F6 adds trust weighting; this phase keeps the plain average and the visible threshold).
- Rating needs a confirmed e-mail and an account at least 24 hours old (cheap brake on fake accounts, same idea as the referral age rule).

### 2. Reviews
- Optional text with a rating: 20 to 1,500 characters, plain text only (no HTML, no links, no images; links are rejected, not stripped, so nothing is silently changed). One review per user per fragrance; edit and delete by the author at any time.
- Optional structured chips from a fixed vocabulary (longevity, projection, occasion, season) so useful data exists without free text.
- States: `pending` -> `published` or `rejected`; `hidden` (by a moderator after a report); `deleted`. New reviews are held until a moderator approves for the first 3 reviews of an account, then publish at once and are checked after the fact (decision 8.2).
- Shown with the author's chosen nickname only (decision 3). The review page never shows e-mail, date of birth or plan.

### 3. Collections
- A user can create up to 10 collections (Free) or 50 (paid), each with a name (60 characters) and optional description (300 characters), holding up to 100 fragrances.
- Visibility: `private` (default) or `public` (needs a reviewed name and description, same text rules as reviews). Public collections get a page `/{lang}/collections/{id}` (noindex until moderated).
- The existing favorites list stays as it is; a collection is a named, shareable list.

### 4. Reporting and moderation
- Every public review and collection has a "Report" button (signed-in, rate limited, one report per user per item, reason from a fixed list plus optional 200 characters).
- Admin panel gets a moderation queue: pending items and reported items, with approve, reject, hide and restore, each action written to the append-only `admin.actions` log (same pattern as the other admin actions). A rejected or hidden item tells the author the reason category.
- Admin actions that remove content require the admin's password re-entry, as the other destructive admin actions do.
- Automatic checks before anything is shown: length, no links, a small local word list (no external service, no cost), and a per-account cap of 5 new reviews per day.

### 5. Data and privacy (new personal data)
- New schema `community` (module `Scentia.Community`): `ratings`, `reviews`, `collections`, `collection_items`, `reports`. Every row keys on the user id; the module implements `IUserDataEraser` and `IUserDataExporter`.
- On account deletion: ratings and private collections are deleted. Reviews and public collections are deleted too (no orphan "deleted user" text), reports the user filed are anonymised, reports about their content are removed with it.
- `docs/DATA_PRIVACY.md` is updated in the same PR (purpose: public community content; legal basis and retention to be confirmed with the lawyer).
- The module references only `Scentia.Contracts` (architecture tests enforce this). It needs one new port, `IFragranceLookup`, to check that a fragrance exists.

### 6. API (all signed in except public reads; `/api/v1/me*` rate limited)
- `PUT/DELETE /api/v1/fragrances/{id}/rating`, `PUT/DELETE /api/v1/fragrances/{id}/review`
- `GET /api/v1/fragrances/{id}/community` (public: summary and published reviews, page of 10, no user ids, only display names)
- `GET/POST /api/v1/me/collections`, `PUT/DELETE /api/v1/me/collections/{id}`, `PUT/DELETE /api/v1/me/collections/{id}/items/{fragranceId}`
- `GET /api/v1/collections/{id}` (public collections only)
- `POST /api/v1/reports`; admin: `GET /api/v1/admin/moderation`, `POST /api/v1/admin/moderation/{id}/{action}`
- Allowed and denied tests for each (not signed in, other user's item, banned account, too-new account, over limits, forged ids).

### 7. Web
Fragrance page gets a "Community" section (stars, summary or "not enough ratings", reviews, write/edit form). Account gets "My collections". `/collections/{id}` for public ones. All text in en and tr, keyboard-only usable, axe clean, stars as a radio group (not colour only). Same flat dark style as the redesign.

## Security (Red/Blue gate for this phase)
Stored XSS (plain text only, output encoded), spam and fake-review farming (age, rate, caps, moderation), review bombing from new accounts, enumeration of users through reviews (display name only), IDOR on edit/delete, harassment (report and hide path, block of repeat offenders by admin lock), data leaks in the export. The gate report is `docs/security-gates/F5-community.md`.

## Out of scope
Trust-weighted rankings and trends (F6), prices and sellers (F7), photos and videos (not allowed in v1), replies and comments on reviews, following users, e-mail notifications.

## Legal note (for the lawyer, not decided here)
Publishing user content makes the site a host of third-party content. Notice-and-action, the terms of use and the privacy notice need review for Turkey (and the EU if we serve it) before launch. This design only provides the technical hooks: reports, hiding with a reason, an audit log, and deletion on request.

## 8. Questions for the owner
1. Reviews and ratings for everyone with a confirmed account, or only paid plans? (Recommended: everyone; collections limits differ by plan.)
2. First 3 reviews of each account held for approval, then publish immediately? (Recommended; the alternative is to hold all, which slows a young community.)
3. Public display name: the account name as given at sign-up, or a separate nickname the user picks? (Recommended: separate nickname, unique, changeable once a month.)
4. Public collections in v1, or keep collections private until the community has moderators? (Recommended: include, they are what people share.)
5. Who moderates at first: only you, through the admin panel? (Assumed yes.)

## Plan (after approval, slices, each its own PR)
1. Community module, ratings and summary, tests. 2. Reviews and moderation queue. 3. Collections. 4. Web pages and e2e. 5. Red/Blue gate report and privacy update.
