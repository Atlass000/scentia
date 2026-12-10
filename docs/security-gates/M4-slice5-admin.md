# Security gate report: M4 slice 5 (admin area)

Date: 2026-12-10. Scope: module `Scentia.Admin`, the admin parts added to Identity, Catalog, Billing and Referrals (through `Scentia.Contracts`), the `/admin` pages. Method:
`SECURITY_GATE.md`. Every attack below is an automated test against our own code.

Honest limit: written and run by the same team that built it; an independent test is planned for M7. The admin area is the most powerful part of the product, so it
gets that review first.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-A-a | Medium | Admin accounts are protected by a password only (no second factor). A stolen or guessed admin password would give full admin power | **Open on purpose, must be done before launch:** two-factor sign-in for admins is its own slice in M5 (owner decision). Until then: role from configuration only, role re-checked per request, password re-entry for lock/unlock/sign-out, full audit. Do not put real admin addresses in production config before M5 is done. |
| RT-A-b | Low | Re-entering the password for sensitive actions counts failed tries as login failures, so someone with a stolen admin *session* could lock the admin out by guessing | Accepted: this is the intended protection against guessing; the admin unlocks after 15 minutes or another admin can unlock them (admins cannot be locked from the panel). |
| RT-A-c | Info | Admins can see user e-mail addresses (needed to support users) | Mitigated by the audit trail: every view of one user is recorded; lists are paged at 25 and need a search. |
| RT-A-d | Info | An empty `Admin:Emails` list means nobody is admin (and existing admins lose the role at the next start) | Intended, safe default. |

No Critical or High findings.

## Attacks tried and held

- Walking **every** admin endpoint: signed out gives 401, a normal signed-in user gives 403 (fails the build if a new admin endpoint is added without the policy, a rate limit, or if one is anonymous).
- Becoming admin through the app: there is no way; only confirmed accounts named in `Admin:Emails` get the role, matching ignores case, unconfirmed or unknown addresses get nothing, and everyone not listed loses it.
- Revoked admin: access ends on the very next request (the role is read from the database, not from the cookie).
- Lock, unlock and sign-out: wrong or missing password gives 403 and changes nothing; six wrong tries lock the admin's own sign-in; a locked user's sessions end at once and they cannot sign in; unlocking restores it; admins (including the caller) cannot be locked or signed out from the panel; unknown users give 404.
- Catalog edits: empty names, out-of-range years, bad gender or category (including numbers like "7"), control characters, too-long values, unknown and malformed ids are refused with reasons and change nothing; a valid edit keeps the id and writes old and new values to the audit trail; an edit that changes nothing writes nothing.
- Hide and unhide change what visitors see at once and are audited.
- Search: `%`, `_`, `\`, quotes and `DROP TABLE` strings are plain text and match nothing; paging is clamped (page at least 1, 25 rows at most).
- Secrets: the user view contains no hash, security stamp, IP address or password; answers are `Cache-Control: no-store`; the pages are `noindex`.
- Audit trail: the interface has only write and list, and there is no non-GET endpoint under `/audit`.
- Rate limit: admin endpoints return 429 under a flood.
- Health: the dashboard checks every module's database and pending migrations and reports a problem instead of failing.
- Architecture: Admin layers kept, modules reference only Contracts (Admin included), the admin policy and rate limit on every endpoint.
- Web: all admin pages are axe-clean; an ordinary user only sees "You do not have access to this page." and no admin links.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| RT-A-a (no two-factor for admins yet) | Medium | M5, before launch |
| Admin and user sessions use the same cookie lifetime (30 minutes idle, 12 hours absolute) | Low | M5, together with two-factor (shorter admin sessions) |
| Fragrance suggestion queue (F-10) not built | Info | later slice |
| Everything from slices 2 to 4 still open (proxy address, history clean-up, double checkout before live payments, account farming) | see those reports | M5/M6 |

## Result

Gate passed for M4 slice 5. M4 can be closed once the owner approves.
