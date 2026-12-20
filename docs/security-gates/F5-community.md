# F5 gate report: community v1 (ratings, reviews, collections, moderation)

Date: 2026-12-19. Scope: `apps/api` (new module `Scentia.Community`, `Scentia.Admin` moderation, `Scentia.Contracts`), `apps/web` (fragrance page, account page, `/{lang}/collections/{id}`, `/admin/moderation`).
Design: `docs/superpowers/specs/2026-12-19-f5-community-v1-design.md` (approved by the owner). Built in four pull requests: ratings (#75), reviews and moderation (#76), collections (#77), web (#78).

## What was built
- Ratings: 1 to 5 stars, one per user and fragrance, set, changed and removed by the author. The public summary shows count and average; below 5 ratings it says "not enough ratings yet" and no average.
- Nickname: separate from the account name, unique ignoring case, 3 to 24 letters/digits/dot/dash/underscore, reserved words refused, changeable once every 30 days (capitalisation changes are free). Needed before a review or a public collection. Only the nickname is ever public.
- Reviews: 20 to 1500 characters, plain text only. Markup characters, links, addresses, `javascript:` style schemes and a small local word list are refused (rejected, never silently changed). Fixed tag vocabulary (longevity, projection, season, occasion). A review needs a rating and a nickname. The first 3 approved reviews of an author are held for a moderator, then new reviews publish at once; an edit goes through the same gate, so a trusted review cannot be swapped without a look for a new author. Caps: 5 new reviews per account per 24 hours, accounts younger than 24 hours cannot rate, review or share.
- Collections: up to 10 (Free) or 50 (paid) per user, 100 fragrances each, name 2 to 60 and description up to 300 characters under the same text rules, private by default. Public ones have a page that shows the nickname only and is `noindex`. Private, hidden and unknown collections answer the same 404.
- Reports and moderation: signed-in users report published reviews and public collections with a fixed reason list and an optional 200-character note, one report per user and item. The admin queue lists held reviews and reported items; approve, reject, hide and restore, each in `admin.actions`; rejecting and hiding need the admin's password again and a reason category that the author can see.
- Privacy: new rows in `docs/DATA_PRIVACY.md`; the module has an eraser and an exporter (nickname, ratings, reviews, collections with fragrances, reports filed). Erase removes reviews, public collections, reports about them and reports the user filed.
- Web: community section on the fragrance page (star radio group, nickname, review form, list with report), "add to collection", "My collections" on the account page, public collection page, moderation page in the admin panel; English and Turkish, API refusals translated.

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F5-a | SQL-looking and unusual text in a review | stored and returned as plain text, parameterised queries; tested |
| RT-F5-b | Script, HTML and `javascript:` links in review text | all refused with 400 (the `javascript:` and markdown-link cases were found by this test and fixed in this phase); React renders review text as text, e2e checks that `<img onerror>` text stays text and `window.__pwned` stays unset |
| RT-F5-c | Forged `userId` or `status` in the request body (write for someone else, skip moderation) | ignored; the user comes from the session, the status from the server rule; tested |
| RT-F5-d | Cross-site write from another origin | 403, nothing stored; tested for `https://evil.example` and `null` |
| RT-F5-e | Public answers leaking people or moderation data | no cookie, no user id, no e-mail, no reason in the public summary and review list; tested |
| RT-F5-f | Ordinary user or visitor in the moderation queue | 403 and 401; the admin architecture tests cover the new routes (admin policy, rate limit, never anonymous) |
| RT-F5-g | Reading or changing someone else's private collection, probing ids | same 404 for private, hidden and unknown (bodies equal apart from the trace id); my-list endpoints answer only for the owner; tested |
| RT-F5-h | Report flooding against one review | one report per user and item (409 afterwards); tested |
| RT-F5-i | Review farming with new or fake accounts | accounts under 24 hours refused (409), 5 new reviews per day (429), first 3 reviews held, average hidden below 5 ratings; sign-up already has the disposable e-mail block and the Turnstile check; tested |
| RT-F5-j | Nickname squatting and impersonation of staff | reserved words refused; case-insensitive uniqueness enforced by a unique index; tested |
| RT-F5-k | Racing the 100-item limit of a collection | per-collection database lock; 98 added, then 6 parallel adds give exactly 2 successes; tested |
| RT-F5-l | IDOR on edit and delete of reviews and collections | every call keys on the session user; another user's id answers 404; tested |
| RT-F5-m | Deleted account leaving public text behind | erase removes reviews, public collections, nickname and reports; the public page then answers 404; tested |
| RT-F5-n | Removing content as a hijacked admin session | reject and hide need the password again (wrong password 403, counts towards lockout); tested |

## Blue team
No new outside call, no new cookie, no new header and no new package. Every `/api/v1/me*` and write endpoint is signed-in only and uses the `me` rate limit; the only new anonymous endpoints are two cached reads (`/fragrances/{id}/reviews`, `/collections/{id}`) in the architecture allow list with the `public` rate limit. The reports table stores no free text from the public beyond the 200-character note, which only moderators read. Moderator actions are in the append-only audit log with the action and the reason category, never the password.

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 492 passed (architecture tests, community rules, API cases, red team, erase and export).
Web: lint, `tsc --noEmit`, `check:i18n` (588 keys), `check:contrast`, `build`, full Playwright suite (126 tests, axe on the new pages and the moderation panel, CSP violation checks) pass.
Not run here: Lighthouse budgets (they run in CI; the fragrance page was already close to its LCP limit), and the community flows against a real PostgreSQL through the browser (the e2e uses the mock API; the API tests use real PostgreSQL).

## Open
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F5-a | Nicknames may use any Unicode letter, so look-alike letters could imitate another nickname | Medium | **Fixed.** Only Latin letters (with Turkish letters), ASCII digits and `_ . -` are allowed. Uniqueness and reserved words are checked on a folded form (ı/i/l/1, o/0, rn/m, vv/w, separators dropped), so `Adm1n` and `a.d.m.i.n` count as `Admin`. |
| F5-b | The word list is tiny and local; spam in other languages or with spaced-out links passes the automatic check | Medium | **Nicknames: fixed.** About 45 role, staff and brand words (English and Turkish) are matched on the whole skeleton, "scentia" and a short slur list anywhere in it, and a few words that sit inside ordinary names ("cunt", "dick", "nazi") only as the whole nickname. **Review text: still open.** Rely on held first reviews and reports; grow the list from real reports; consider a free classifier later |
| F5-c | Public collections appeared at once (only reviews were held) | Medium | **Fixed.** A collection that goes public (or whose words change while public) is held until a moderator approves it, with the same rule as reviews: the first 3 approved public items of an account (published reviews and approved public collections together, `Community:HeldReviews`) wait, then the owner is trusted. Held collections answer 404 like private ones, cannot be reported, do not count in scores, and show in the pending moderation queue (approve, or reject with a reason: it goes back to private). Tests `HeldCollectionTests`, e2e in community.spec.ts |
| F5-d | Partly fixed 2026-12-20: 3 reports from different accounts at least 7 days old hide a review or collection until a moderator restores it (`Community:AutoHideReports`, `Community:ReporterMinAgeDays`); moderators have a Hidden queue with Restore. Tested, including that brand-new accounts cannot hide anything together. Still open: the owner is the only moderator | Low | add a second moderator role before launch |
| F5-e | Hidden reviews and collections have no list in the admin panel, so "restore" exists in the API but cannot be reached from the web | Low | add a "hidden" queue view |
| F5-f | The average is a plain mean over users who may be new; no trust weighting | Low | F6 (rankings and trends) |
| F5-g | A nickname proves that a name is taken (needed for uniqueness); rate limited but not hidden | Low | accepted |
| F5-h | Legal basis, retention and notice-and-action for user content in Turkey (and the EU) are not decided | High for launch | lawyer review before F9; the technical hooks (report, hide with reason, audit, erase) exist |
| F5-i | Public pages are cached for 60 seconds, so a hidden review or collection can stay visible for up to a minute | Info | accepted |

No Critical findings. F5-h blocks a public launch of the community features, not this phase.
