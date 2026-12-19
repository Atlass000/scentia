# F9 gate: closed pilot invitations

Date: 2026-12-20. Scope: `Scentia.Identity` (`Invitations`, `/api/v1/auth/register` with `inviteCode`, `GET /api/v1/auth/pilot`), `Scentia.Admin` (`/api/v1/admin/invitations`), web register field, footer note, `/admin/invitations`.
Status: first part of F9 (design: `docs/superpowers/specs/2026-12-20-f9-pilot-and-launch-design.md`, chosen by the owner: closed pilot, 30 to 50 people). The launch blockers in that design are not done yet.

## Built

- Codes: 10 characters from a 30-letter alphabet without look-alikes (about 49 bits), made by the system random generator, shown once, kept only as a SHA-256 hash, not linked to the account that used them.
- Sign-up checks the code for every address (new or known) before anything else, so the answer never tells whether an address exists. The code is used up only for an address that is really new, with one atomic `UPDATE ... WHERE used_at IS NULL AND expires_at > now`.
- Admin can make 1 to 50 codes valid for 1 to 60 days; the audit trail keeps the count and days, never the codes.
- `Pilot:InviteRequired=false` (default) leaves sign-up exactly as before.

## Red Team

| Id | Attack | Result |
|---|---|---|
| RT-F9-a | Sign up with no code, an empty one, a wrong one, or markup in the code | refused (400), nothing stored; tested |
| RT-F9-b | Reuse a code, with or without the dash, in lower case | second use refused; tested |
| RT-F9-c | Six parallel sign-ups with one code | exactly one succeeds; tested |
| RT-F9-d | Use an expired code | refused; tested |
| RT-F9-e | Find out whether an address is registered by sending a bad code | same answer for known and new addresses; tested |
| RT-F9-f | A known address burns a second code | it does not; tested |
| RT-F9-g | Read codes from the database | only hashes; tested |
| RT-F9-h | Guess codes | about 49 bits plus the `auth` rate limit per address; not tested beyond the limit existing |
| RT-F9-i | Ordinary user or signed-out visitor calls the admin invitation endpoints | 401 or 403 (the existing walk over every admin route covers the new ones) |
| RT-F9-j | Huge batch or lifetime | capped at 50 codes and 60 days; tested |

## Open findings

| Id | Finding | Severity | Plan |
|---|---|---|---|
| F9-a | Anyone holding a code can sign up; a code passed on to a stranger works (same as any invitation system) | Info | admin sees used and open counts; label codes per batch |
| F9-b | A sign-up that fails after the code was used up (rare database error) burns the code | Low | admin makes another |
| F9-c | Error text for the code field is English only (like the Turnstile error) | Low | translate with the other sign-up errors |
| F9-d | The feedback link needs an address from the owner | Info | **Built.** Set `Pilot__FeedbackEmail`; the footer note then shows a mailto link (hidden when unset or not a single plain address; tested). The address is public by design and kept out of git |
| F9-e | Launch blockers B1 to B8 of the design are still open (server, domain, mail, Turnstile keys, legal review, restore drill) | Blocker | owner accounts come last, then the staging gate |

Tests on this branch: 619 API tests and 140 Playwright tests pass; web lint, tsc, i18n, contrast and build are clean.
