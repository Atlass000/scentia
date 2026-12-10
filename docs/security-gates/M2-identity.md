# Security gate report: M2 Identity

Date: 2026-12-10. Scope: sign-up, e-mail confirmation, sign-in, session, password reset and change, account deletion,
audit log, web pages, containers and CI added in M2. Method: `SECURITY_GATE.md`, attacks run only against the local test
database with fake data. Every attack is an automated test in `apps/api/tests/Scentia.Api.Tests/RedTeamTests.cs`.

Honest limit: this is a review and test pass by the people who wrote the code, not an independent penetration test (that is
planned for M7). It lowers risk; it does not prove there are no leaks.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-01 | Medium | Account pre-hijacking: the sign-up form let the person registering choose the password. Someone could register a victim's address with their own password and wait for the victim to follow the confirmation mail. | **Fixed.** Sign-up now takes only name and address; the password is chosen on the confirmation page, after proving the mailbox. |
| RT-02 | Medium | Design check for the fix above: a confirmation link must never set a password on an account that already has one (replay). | **Prevented and tested** (link only works while sign-up is unfinished). |
| RT-03 | Low | Sign-up squatting: after a half-finished sign-up the address owner could not get a fresh link. | **Fixed.** Registering again before confirming sends a new link. |
| RT-07 | Medium | Privacy: deleting an account left the user's IP addresses and browser strings in the audit log. | **Fixed.** They are erased on deletion; only the opaque id stays. |
| RT-09 | Low | No limit on request body size. | **Fixed.** 64 KB limit (413), enforced by our middleware and by Kestrel. |
| RT-12 | Low | Password reset links were valid for 24 hours. | **Fixed.** 1 hour, single use. |

Attacks that were tried and held (no finding): swapping tokens between users (RT-04), reset ending old sessions and old links
dying after a password change (RT-05), session of a deleted account (RT-06), Host header injection in mailed links (RT-08),
foreign, `null` and look-alike origins and CORS (RT-10), spoofed `X-Forwarded-For` against the rate limit (RT-11), tampered
session cookie (RT-13). Earlier suites also cover enumeration, lockout, cookie flags, CSRF, mass assignment and the endpoint
allow-list.

Note on evidence: RT-01, RT-03, RT-07, RT-09 and RT-12 were found by reading the code against the checklist and were fixed
together with their regression tests; the tests were written for the fixed behaviour, so there is no recorded "red" run of
them against the old code.

## Accepted or open (for the owner)

| Item | Severity | Why accepted for now | Revisit |
|---|---|---|---|
| Someone who knows an address can lock that account for 15 minutes by failing sign-in 5 times | Low | Standard trade-off against password guessing; per-IP rate limit limits the damage | M4 (CAPTCHA or progressive delay) |
| Reset mail is only sent for real accounts, so response time could hint at existence | Low | Needs many probes; the rate limit blocks mass probing | M4 (mail queue) |
| No per-address limit on reset or confirmation mails (only per IP) | Low | Same | M4 |
| Registrant chooses the display name shown to the account owner after confirmation | Info | Cosmetic; the owner can edit it once profile editing exists | M4 |
| Web CSP still allows inline scripts | Medium (for the web app) | Next.js needs nonces to remove it; no user content is rendered yet | M3 |
| Client IP behind a proxy, key encryption at rest, retention job, alerting | per `THREAT_MODEL.md` | Need the real hosting setup | M6 |

## Result

Critical and High findings: none. All Medium findings from the identity module are fixed; the one open Medium (web CSP) is
scheduled for M3 and needs the owner's written acceptance to carry over.
