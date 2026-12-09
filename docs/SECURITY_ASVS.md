# Security: OWASP ASVS Level 2 tracker

Status: approved by the owner (M1), 2026-12-09. Target: ASVS 5.0 Level 2 (check the current version
number when M2 starts). Replaces the Firestore parts of `SECURITY_MODEL.md` once the rebuild reaches parity.
Each row gets a status (`todo`, `designed`, `implemented`, `verified`) and a link to the test or document that proves it.
A milestone does not close with a row open unless the owner accepts an exception here.

| Chapter | Our approach | Milestone | Status |
|---|---|---|---|
| V1 Encoding and sanitization | Output encoding by React/Next.js; parameterized queries only (EF Core); no HTML from users | M4 | todo |
| V2 Validation and business logic | Server-side validation on every endpoint (FluentValidation); business rules in Domain with tests; quota and referral rules enforced server-side | M2/M4 | todo |
| V3 Web frontend security | CSP, `X-Content-Type-Options`, frame protections, Secure/HttpOnly/SameSite cookies, no secrets in the bundle | M3/M4 | todo |
| V4 API and web service | Versioned REST, deny-by-default authorization, content-type checks, rate limiting, problem-details errors without internals | M2/M4 | todo |
| V5 File handling | No user file uploads in v1 (avatars deferred) | — | n/a |
| V6 Authentication | Identity: Argon2id/PBKDF2 per Identity defaults, breached-password check, lockout, e-mail verification, MFA-ready, no SMS | M2 | todo |
| V7 Session management | Server-side session, rotation on login, absolute and idle timeout, logout everywhere, CSRF protection | M2 | todo |
| V8 Authorization | Policy per endpoint, ownership checks from the session user (never from client ids), admin role, audited admin actions | M2 | todo |
| V9 Self-contained tokens | Only for short-lived e-mail links (verification, reset); signed, single-use, expiring | M2 | todo |
| V10 OAuth and OIDC | Google/Apple via authorization code + PKCE, state and nonce checked | M2 | todo |
| V11 Cryptography | TLS 1.2+, platform crypto only, keys in the host secret store, rotation procedure | M2/M6 | todo |
| V12 Secure communication | HTTPS everywhere, HSTS, internal traffic on a private network | M6 | todo |
| V13 Configuration | Secrets out of git, hardened containers (non-root, minimal images), dependency and image scanning in CI, no debug in production | M2/M6 | todo |
| V14 Data protection | Data inventory, minimal collection, encryption at rest (managed DB), no sensitive data in logs, retention, erasure and export | M2/M6 | todo |
| V15 Secure coding and architecture | Threat model per module, architecture tests, SAST and dependency checks in CI, SBOM | M1–M5 | designed |
| V16 Logging and error handling | Structured logs, security event audit log, no stack traces to clients, alerting | M6 | todo |
| V17 WebRTC | not used | — | n/a |

## Supporting work

- Red/Blue gate at every milestone: `SECURITY_GATE.md` (ADR-019).
- Threat model (STRIDE per module) in `docs/THREAT_MODEL.md`: written in M2, reviewed each milestone.
- OWASP Top 10 mapped to the chapters above at M5.
- Independent review (second pair of eyes, ideally an external pentest) in M7 before pilot.
- Responsible disclosure: `SECURITY.md` with a contact address, added in M2.
