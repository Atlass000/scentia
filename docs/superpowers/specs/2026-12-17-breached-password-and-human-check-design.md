# Design: breached-password check and human check (M5-d, M5-e)

Status: proposed, waiting for owner approval. Owner chose option B (Cloudflare Turnstile) on 2026-12-17. Both items are free (no paid service).

## 1. Breached-password check (ASVS V6.2.4)

Reject a new password that appears in known breaches, on register-confirm, reset and change.

- Source: Have I Been Pwned "Pwned Passwords" range API (`https://api.pwnedpasswords.com/range/{first 5 chars of SHA-1}`). Free, no key.
  Privacy: k-anonymity. Only the first 5 hex characters of the SHA-1 leave the server, never the password or the full hash. Request header `Add-Padding: true` hides the real result count.
- New `BreachedPasswordValidator` (an `IPasswordValidator<AppUser>`, next to `CommonPasswordValidator`). Rejects when the suffix is found with count >= 1.
- Outbound call rules: fixed host, https only, no redirects, 2 s timeout, response size cap, no cookies, generic User-Agent without project or user data.
- If the service is down or slow, **fail open** (the existing common-password list and length rule still apply) and log a warning. Rationale: sign-up must not stop because a third party is down. Setting `Security:BreachCheck:FailClosed=true` is available later.
- Config `Security:BreachCheck:Enabled` (default true; tests use a fake handler so they never reach the network). Production compose must allow egress to `api.pwnedpasswords.com` only.
- Message to the user: "This password appeared in a data breach. Choose another one." Web i18n keys en + tr.
- `docs/DATA_PRIVACY.md`: add the processor row (hash prefix only) and mention it in the privacy page draft.

## 2. Human check against fake accounts (RT-R-a)

Goal: make mass account creation (referral farming, spam) expensive, without a third-party tracker.

- Option A (recommended): self-hosted proof-of-work challenge, in the style of ALTCHA (MIT licence, no third party, no cookies, no personal data).
  Server `GET /api/v1/auth/challenge` returns `{salt, difficulty, expires, signature}` (HMAC with a server key, 5 minute lifetime, single use via a short-lived cache). The browser finds a number `n` so that `SHA-256(salt + n)` has the required leading zero bits (about 0.5 to 1 s on a phone) and sends `{salt, n, signature}` with the register request. The server verifies signature, expiry, single use and the work.
  Difficulty grows when one address asks for many challenges (adaptive). Works without JavaScript off-site, no cookie banner impact, accessible (no puzzle to solve).
- Option B: Cloudflare Turnstile (free). Stronger against bots, but needs a Cloudflare account, a third-party script (CSP change), and a privacy and cookie-banner entry.
- **Decision (owner): B, Cloudflare Turnstile.** Implementation plan:
  - `IHumanCheck` port in Identity; `TurnstileHumanCheck` posts `{secret, response, remoteip?}` to `https://challenges.cloudflare.com/turnstile/v0/siteverify` (fixed host, https, no redirects, 3 s timeout). The IP is not sent.
  - Register request carries `humanToken`; missing or failed token is 400. `Security:HumanCheck:Enabled` default true, refused as false in Production. Verification outage fails closed for register (sign-up waits, nothing else is affected).
  - Tests and e2e use a fake `IHumanCheck` (Turnstile's published test keys are not needed).
  - Web: Turnstile widget on the sign-up page only, loaded from `challenges.cloudflare.com` with the CSP nonce (`script-src`, `frame-src`, `connect-src` for that host only on `/register`). Cookie banner and privacy page text updated (Cloudflare as processor, strictly necessary for abuse prevention).
  - Needs from the owner: a free Cloudflare account, one Turnstile widget (site key public, secret key stored only in the server secrets, never in git).
  - Option A stays described above as the fallback if the owner later wants no third party.
- Applies to: register only (login already has lockout and rate limits). Referral reward rules stay as they are.
- Tests: valid proof accepted once; replay, expired, tampered, wrong difficulty and missing proof rejected; register without proof is 400.

## Out of scope
Phone verification, paid CAPTCHA, device fingerprinting (privacy cost).

## Security gate
Red/Blue report `docs/security-gates/M5-leftovers.md`: replay of challenges, challenge flooding (rate limit), HIBP outage behaviour, privacy of the range request.
