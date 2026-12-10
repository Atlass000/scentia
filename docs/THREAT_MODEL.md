# Threat model: Identity module (M2)

Method: STRIDE per asset, plus abuse cases. Written in M2, reviewed at every milestone gate (`SECURITY_GATE.md`).
Scope: sign-up, e-mail confirmation, sign-in, session, password reset and change, account deletion, audit log.
Out of scope until later milestones: payments, catalog admin, hosting (M6), social sign-in.

## Assets

| Asset | Why it matters |
|---|---|
| Password hashes (`identity.AspNetUsers`) | Offline cracking if the database leaks |
| Session cookie `__Host-scentia` | Whoever holds it is the user |
| E-mail links (confirm, reset) | A reset link is a password |
| Personal data (e-mail, display name) | Privacy, legal duty (see `DATA_PRIVACY.md`) |
| Data protection keys (`DataProtectionKeys` table) | Forging cookies and tokens if stolen |
| Audit log | Evidence for investigations; must not become a leak itself |

## Trust boundaries

Browser, then Next.js (same-origin proxy for `/api/*`), then the ASP.NET Core API, then PostgreSQL, and the SMTP relay.
The browser is untrusted. The web app holds no secrets and no tokens (the cookie is HttpOnly).

## Threats and controls

| # | STRIDE | Threat | Control | Proof |
|---|---|---|---|---|
| T1 | Spoofing | Password guessing / credential stuffing | Lockout after 5 failures for 15 min; per-IP rate limit on every auth endpoint (429); 12+ character minimum and common-password list | `LoginTests`, `RateLimitTests`, `RegistrationTests` |
| T2 | Spoofing | Finding out who has an account (enumeration) | Same answer and similar work for known, unknown and unconfirmed addresses on register, login, forgot-password and token endpoints | `RegistrationTests`, `LoginTests`, `AccountTests` |
| T3 | Spoofing | Stolen or guessed session | Random cookie, HttpOnly, Secure, SameSite=Strict, `__Host-` prefix; idle 30 min, absolute 12 h; security stamp checked on every request | `LoginTests`, `AccountTests` |
| T4 | Tampering | CSRF on state-changing requests | SameSite=Strict plus an Origin check that rejects any other origin | `LoginTests.Cross_origin_*` |
| T5 | Tampering | Mass assignment (client sets role, confirmed flag, id) | Request records contain only the fields we accept; extra JSON is ignored | `RegistrationTests.Extra_json_fields_*` |
| T6 | Tampering | Header injection through the display name in mail | Name is validated and mail headers are built by MailKit, not by string concatenation | `RegistrationTests` |
| T7 | Repudiation | "I never changed my password" | Audit log for sign-in, failure, logout, confirm, reset request, reset, change, delete (no passwords, no e-mail addresses) | `LoginTests`, `AccountTests` |
| T8 | Information disclosure | Stack traces and internals in errors | Problem-details responses only; exception handler; no stack traces | `HealthTests` |
| T9 | Information disclosure | Route discovery by anonymous callers | Deny-by-default: unknown routes answer 401 like protected ones | `HealthTests`, `ArchitectureTests` |
| T10 | Information disclosure | Leaked reset or confirmation link | Data-protection tokens; reset links 1 h, confirmation links 24 h; bound to the security stamp; a password change kills older links and sessions | `AccountTests` |
| T11 | Denial of service | Huge inputs to the hasher; request floods | Length caps (128 for passwords, 254 for e-mail, 2048 for tokens); 64 KB body limit; rate limiting | `RegistrationTests`, `LoginTests`, `RedTeamTests` RT-09 |
| T12 | Denial of service | Mail flooding a victim through forgot-password | Per-IP rate limit. Residual risk: many IPs can still send a few mails; per-address throttling is planned (see below) | `RateLimitTests` |
| T13 | Elevation of privilege | Forgotten authorization on a new endpoint | Fallback policy requires sign-in; an architecture test lists every anonymous endpoint; adding one needs a code change to the list | `ArchitectureTests` |
| T14 | Elevation of privilege | Layering shortcuts (domain talking to the database) | Architecture tests on namespaces | `ArchitectureTests` |
| T16 | Spoofing | Pre-hijacking: attacker registers the victim's address with a password they know | The password is chosen only on the confirmation page (after the mailbox is proven); a link cannot set a password on a finished account | `RedTeamTests` RT-01, RT-02 |
| T17 | Information disclosure | IP and browser data kept after account deletion | Erased from the audit log on deletion | `RedTeamTests` RT-07 |
| T15 | Tampering | Stale session after password change | Security stamp validated on every request (interval zero) | `AccountTests.Change_password_*` |

## Accepted and open risks (for the owner)

1. **Forgot-password response time.** Known addresses send a mail, unknown ones do not, so a patient attacker could measure the
   difference. Fix planned with a background mail queue (M4); until then the rate limit makes mass probing impractical.
2. **Per-address throttling** of reset mails is not implemented yet (only per IP). Planned M4.
3. **Client IP behind a proxy.** Rate limiting and the audit log use the connection address. Forwarded headers must be configured
   with the real proxy at hosting time (M6), otherwise all users look like one address.
4. **Data protection keys are stored unencrypted in the database.** Acceptable for development; encrypt them with a key from the
   host secret store in M6.
5. **No breached-password online check** (k-anonymity API) yet; we use a local common-password list. Revisit in M4.
6. **No MFA yet.** The module is MFA-ready; TOTP is scheduled after launch scope is agreed.
7. **Audit log has no retention job yet** (M6), and no alerting on bursts of failures (M6).

The M2 gate results are in `docs/security-gates/M2-identity.md`.
