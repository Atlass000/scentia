# Security gate report: M4 slice 2 (favorites, history, plan limits, export)

Date: 2026-12-10. Scope: modules `Scentia.Library` and `Scentia.Contracts`, changes to Identity (deletion, export) and to the
catalog search (limits, history), account page, favorite button, finder quota messages. Method: `SECURITY_GATE.md`. Attacks run
against our own code and a fake source; each is an automated test.

Honest limit: written and run by the same team that built it; an independent test is planned for M7.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-L-a | Medium | Search answers had `Cache-Control: public` from slice 1. With per-user limits they carry the caller's remaining searches and a shared cache could also serve an answer without counting it | **Fixed before merge.** Search answers are `private, no-store`; tests check it. |
| RT-L-b | Low | `GET /api/v1/me` had no rate limit | **Fixed.** It uses the same per-address limit as the other signed-in reads; an architecture test now requires a limit on every `/api/v1/me/*` endpoint. |

No Critical, High or Medium findings remain open.

## Attacks tried and held

- IDOR: user B reads, deletes or clears user A's favorites and history, with known ids: nothing is visible or changed (RT-L1).
- Cross-site request with the victim's cookie and a foreign or `null` Origin: refused with 403, nothing changed (RT-L3).
- Limit races: 30 parallel searches against a daily limit of 3 give exactly 3 counted; 6 parallel favorite saves against a limit of 2 give exactly 2.
- Anonymous allowance: forged `X-Forwarded-For` and `X-Real-IP` do not reset it (RT-L4); only a hash is stored.
- Deleted account: its other sessions cannot read, write or export (RT-L5); a wrong password deletes nothing; deleting erases favorites, history and counters and leaves other users' data untouched.
- Export: contains the user's data, no password hash, no other user's address; sent as an attachment with `no-store`.
- Personal answers are never cacheable by others; invalid searches and malformed ids are not counted and do not reach the source.
- Architecture: modules reference only `Scentia.Contracts`; a module with per-user data must implement an eraser and an exporter.
- Web: favorites and account page are axe-clean in both languages; account page redirects to sign-in without a session.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| Behind a reverse proxy all visitors would share one address until forwarded headers are configured (limits and the anonymous allowance would then apply to everyone together) | Medium for production, none today | M6 hosting (must-do, tracked in THREAT_MODEL risk 3) |
| History retention is enforced when the user next searches; a scheduled clean-up job comes with hosting | Low | M6 |
| Limits are the same for everyone (Free) until paid plans arrive | Info | slice 3 (done) |
| Data export is JSON only | Info | on request |

## Result

Gate passed for M4 slice 2.
