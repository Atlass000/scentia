# Security gate report: M5 (hardening and compliance)

Date: 2026-12-10. Scope: everything in the owner's M5 request list (see `docs/superpowers/specs/2026-12-10-m5-hardening-and-compliance-design.md`).
Method: `SECURITY_GATE.md`. Each attack below is an automated test against our own code (293 API tests, 91 browser tests at the time of writing).

Honest limit: written and run by the same team that built the system. It lowers risk and proves each control works; it is not an independent
penetration test (M7) and nobody can promise "zero leaks".

## What was built

| Request | Result |
|---|---|
| 18+ | Declaration **and** date of birth required at sign-up; server checks the exact 18th birthday; both stored with the terms version and time; deleted with the account |
| Launch e-mail and unsubscribe | Separate unticked opt-in; every marketing mail is built by one method that adds a signed, non-expiring unsubscribe link and RFC 8058 one-click headers; unsubscribe page works without signing in; preference in the account page; every change audited. (No marketing mail is sent yet: the mail provider is an M6 decision.) |
| Cookies | Consent banner (Accept all / Essential only), choice kept 6 months, reopen from the footer; no optional cookie exists today and none can be set before consent |
| Renewal terms next to pay button | Auto-renewal, price-on-payment-page, cancel and refund text under every pay button plus a required checkbox; the API refuses checkout without `acceptedRenewalTerms` |
| No photo upload | No upload endpoint exists; the route sweep would show a new one |
| Two-step login for everyone | TOTP (authenticator app) with QR, 10 single-use recovery codes (hashed), mandatory set-up right after the first password sign-in |
| Payments cannot be skipped | Plan comes only from signed Stripe events (unchanged); RT-B-a fixed (see below) |
| No one can sign up as admin | Unchanged and re-tested: role only from `Admin:Emails`, mass-assignment test, route sweeps |
| Hide keys, env check, git leaks | `docs/ENVIRONMENT.md`; Production refuses unsafe settings; gitleaks runs in CI; history scan done by hand (below) |
| Headers, CORS, exposed files, debug | Extra headers (Permissions-Policy, COOP, CORP); tests for headers on every kind of answer, closed CORS, private files not served; error pages never show stack traces |
| Dependencies | New apps: 0 known vulnerabilities (NuGet and npm); all packages used; only major-version jumps pending (EF Core 11, TypeScript 7, ESLint 10), deliberately not taken now |
| Disposable e-mail block | Well-known throw-away providers refused at sign-up |

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-A-a | Medium | Admins had password only | **Fixed**: two-step is mandatory for every account, so admins included; admin routes cannot be reached on a password alone (tested) |
| RT-B-a | Medium | Two checkout pages could create two subscriptions | **Fixed**: one open checkout per user (transactional lock, 30 minutes or until the user comes back), and a second live subscription for a paying user is cancelled at Stripe and never takes over (tested, incl. 6 parallel requests) |
| M5-a | Low | The first sign-in after confirming the e-mail only needs the password, until the authenticator is set up | Accepted: nothing but the set-up page is reachable in that state; whoever sets the password already owns the mailbox |
| M5-b | Medium | Data Protection keys (which encrypt the authenticator secrets) are stored in the same database | Open, M6: encrypt keys with a key from the host secret store. Recovery codes are hashed, so only the secrets are affected |
| M5-c | Medium | A user who loses the phone **and** the recovery codes was locked out | **Fixed**: an admin can reset a user's two-step sign-in (admin password re-entry, admins cannot be reset from the panel, all sessions end, user is mailed, audited as `user.reset_two_factor`). Process rule: the admin must confirm the person's identity outside the app first |
| M5-d | Low | Disposable-mail list is a speed bump; fake accounts on any owned domain still work (RT-R-a) | Open: human check needs an outside service, decide in M6 |
| M5-e | Low | No online breached-password check | Open, M6 (needs an outside call, owner choice) |
| M5-f | Low | Refund of the first payment of a cancelled extra subscription is manual | Open, M6 with real Stripe test mode |

No Critical or High findings.

## Attacks tried and held

- Password right, no second step: `/me`, favorites, subscription, export and admin all answer 401 (swept over **every** endpoint).
- Pending-step endpoints without the pending cookie: 401. After setup the pending step cannot restart setup (409).
- Wrong first code does not enable two-step. A code works once (same or older time step refused). Five wrong codes lock the account even for the right code. Recovery codes work once, case/space/dash insensitive, old ones die when new ones are made (password needed).
- Stored secret is encrypted (not the shared key); recovery codes appear only as SHA-256 hashes.
- RFC 6238 test vectors pass; codes of far-away time steps are refused.
- Every non-public API endpoint answers 401 without a session; every admin endpoint answers 403 to an ordinary user.
- Responses carry nosniff, frame deny, no-referrer, CSP, Permissions-Policy, COOP, CORP, no `Server`/`X-Powered-By`, and no CORS permission; `.env`, `.git`, `appsettings*`, dlls, swagger/openapi, Dockerfile, web.config are not served.
- Hostile names are only ever returned as JSON text; overlong or malformed input is refused; throw-away mail domains are refused.
- Unsubscribe: forged, damaged or other users' tokens change nothing; one-click POST works without cookie or Origin; repeating is harmless.
- Checkout: missing renewal acceptance refused; parallel checkouts give exactly one payment page; failure releases the lock; extra subscription cancelled.
- Production start: unsafe settings (http, `AllowedHosts=*`, no DB TLS, no mail TLS, migrate-on-start, two-step off, live Stripe key) stop the API.
- Git history: 71 commits scanned for AWS/Google/Stripe/GitHub/Slack keys, private keys and password assignments: only test fixtures found, no real secret. (CI gitleaks scans again on every change.)

## Not done in this PR (on purpose)

- Deleting the old Firebase code (`app/`, `backend/`, `admin/`) and making the dependency audit blocking: the repository rules still require three checks that only exist for that code. The owner removes them in the ruleset first, then a separate PR deletes the code.
- Real authenticator-app compatibility test on a phone: the algorithm is tested against the standard vectors, a human check with Google Authenticator belongs in the M6 pilot.
- Legal text: terms, privacy, renewal and age wording are drafts until a lawyer reviews them.

## Result

Gate passed for M5 scope with the open items above (M5-b, d, e, f) tracked for M6 and before launch.
