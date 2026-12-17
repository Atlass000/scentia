# Red/Blue gate: breached-password check and sign-up human check (M5-d, M5-e)

Design: `docs/superpowers/specs/2026-12-17-breached-password-and-human-check-design.md`. Self-assessment by the project team, not an independent test.

## Red team (attacks tried, all as automated tests)
| # | Attack | Result |
|---|--------|--------|
| 1 | Choose a password known from breaches at confirm/reset/change | Rejected with "appeared in a data breach" (`BreachedPasswordTests`) |
| 2 | Make the breach service look down to force-accept a bad password | Accepted on the other rules by design (length, common list); logged. Accepted risk: a weak but unlisted password is still possible during an outage |
| 3 | Padding rows with count 0 read as a hit | Not counted (`Padding_rows_…`) |
| 4 | Oversized or endless answer from the service | Response capped at 256 KB and 5000 lines, otherwise "unknown" |
| 5 | Sign up with no token, a forged token, an over-long token | 400, no mail sent (`HumanCheckTests`) |
| 6 | Cloudflare outage or garbage answer | Sign-up refused (fail closed), everything else unaffected |
| 7 | `"success":"true"` (string) or `false` answers | Only the JSON value `true` passes |
| 8 | Turn the check off in Production | Start-up refuses (`ProductionSettingsTests`) |
| 9 | Other pages load or frame Cloudflare | CSP allows the host on the sign-up page only (e2e) |
| 10 | Extra outbound requests from the sign-up page | e2e RT-W6: only `challenges.cloudflare.com/turnstile/` |

## Blue team (controls)
- k-anonymity range request with `Add-Padding`: password and full hash never leave the server; fixed host, https, no redirects, no cookies, 2 s timeout.
- Turnstile verification: fixed host, no redirects, 3 s timeout, visitor address not sent, secret only in server environment.
- Production settings check requires the Turnstile secret and refuses a disabled check.
- Privacy page, `docs/DATA_PRIVACY.md` and `docs/ENVIRONMENT.md` updated.

## Open
- The check slows nothing for real people, but a determined human-driven farm can still pass it; referral limits (RT-R-a) remain the second layer.
- Real Turnstile keys and the outbound allow-list for `api.pwnedpasswords.com` must be set at deployment (M6 part 2).
- Cookie notice wording for Cloudflare to be reviewed by the lawyer before launch.
