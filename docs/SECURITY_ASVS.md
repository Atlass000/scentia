# Security: OWASP ASVS Level 2 tracker

Status: approved by the owner (M1), 2026-12-09. Target: ASVS 5.0 Level 2 (check the current version
number when M2 starts). Replaces the Firestore parts of `SECURITY_MODEL.md` once the rebuild reaches parity.
Each row gets a status (`todo`, `designed`, `implemented`, `verified`) and a link to the test or document that proves it.
A milestone does not close with a row open unless the owner accepts an exception here.

| Chapter | Our approach | Milestone | Status |
|---|---|---|---|
| V1 Encoding and sanitization | Output encoding by React/Next.js; parameterized queries only (EF Core); no HTML from users | M4 | implemented for the catalog slice (hostile source text rendered as text, `catalog.spec.ts` RT-C1/C2; no raw SQL with user input, `CatalogApiTests` injection cases); rest of M4 todo |
| V2 Validation and business logic | Server-side validation on every endpoint (FluentValidation); business rules in Domain with tests; quota and referral rules enforced server-side | M2/M4 | partly implemented (identity inputs validated with length caps, `RegistrationTests`/`LoginTests`); rest M4; catalog inputs validated against the vocabulary, `CatalogApiTests.Bad_input_*` |
| V3 Web frontend security | CSP, `X-Content-Type-Options`, frame protections, Secure/HttpOnly/SameSite cookies, no secrets in the bundle | M3/M4 | implemented and tested (nonce CSP without inline scripts, headers, same-origin only; `apps/web/e2e/*`; `style-src` still allows inline styles, see M3 gate report) |
| V4 API and web service | Versioned REST, deny-by-default authorization, content-type checks, rate limiting, problem-details errors without internals | M2/M4 | partly implemented (deny-by-default, rate limiting, problem details, Origin check; `ArchitectureTests`, `HealthTests`) |
| V5 File handling | No user file uploads in v1 (avatars deferred) | — | n/a |
| V6 Authentication | Identity: PBKDF2 per Identity defaults, common-password list, lockout, e-mail verification, mandatory two-step sign-in (TOTP + hashed recovery codes), no SMS | M2 | implemented and tested (PBKDF2 Identity default, local common-password list instead of an online breach check, two-step for everyone since M5, see `M5-hardening.md`) |
| V7 Session management | Server-side session, rotation on login, absolute and idle timeout, logout everywhere, CSRF protection | M2 | implemented and tested (cookie session with idle 30 min and absolute 12 h, security stamp on every request, Origin check; `LoginTests`, `AccountTests`) |
| V8 Authorization | Policy per endpoint, ownership checks from the session user (never from client ids), admin role, audited admin actions | M2 | implemented for identity (fallback policy, endpoint allow-list test, user id always from the session); admin area implemented in M4 slice 5 (role from configuration only, re-checked per request, password re-entry for sensitive actions, append-only admin audit, two-factor for admins planned M5); user-scoped library endpoints always use the session user id, cross-user access tested (`LibraryTests` RT-L1, RT-L5), architecture test requires sign-in and a rate limit on every `/api/v1/me/*` endpoint |
| V9 Self-contained tokens | Only for short-lived e-mail links (verification, reset); signed, single-use, expiring | M2 | implemented and tested (`AccountTests`, `RegistrationTests`) |
| V10 OAuth and OIDC | Google/Apple via authorization code + PKCE, state and nonce checked | M2 | todo |
| V11 Cryptography | TLS 1.2+, platform crypto only, keys in the host secret store, rotation procedure | M2/M6 | todo |
| V12 Secure communication | HTTPS everywhere, HSTS, internal traffic on a private network | M6 | todo |
| V13 Configuration | Secrets out of git, hardened containers (non-root, minimal images), dependency and image scanning in CI, no debug in production | M2/M6 | partly implemented (gitleaks, CodeQL, Trivy, NuGet audit in CI; production config in M6) |
| V14 Data protection | Data inventory, minimal collection, encryption at rest (managed DB), no sensitive data in logs, retention, erasure and export | M2/M6 | todo |
| V15 Secure coding and architecture | Threat model per module, architecture tests, SAST and dependency checks in CI, SBOM | M1–M5 | partly implemented (`THREAT_MODEL.md`, `ArchitectureTests`, CodeQL; SBOM later) |
| V16 Logging and error handling | Structured logs, security event audit log, no stack traces to clients, alerting | M6 | partly implemented (identity audit log, no stack traces; alerting and retention in M6) |
| V17 WebRTC | not used | — | n/a |

## Supporting work

- Red/Blue gate at every milestone: `SECURITY_GATE.md` (ADR-019).
- Threat model (STRIDE per module) in `docs/THREAT_MODEL.md`: written in M2, reviewed each milestone.
- OWASP Top 10 mapped to the chapters above at M5.
- Independent review (second pair of eyes, ideally an external pentest) in M7 before pilot.
- Responsible disclosure: `SECURITY.md` with a contact address, added in M2.

## AI features (prompt injection, excessive permissions)

Scentia has no AI/LLM feature today. Natural-language search (F8, ADR-031) is a free rule-based parser, not a model: it only fills the existing structured query and the sentence is never stored or logged. Before one is added, a design and security review is required, and it must follow:
- Model output is untrusted input: never executed, never trusted as a decision about identity, roles or payments, always validated and escaped like user input.
- Retrieved or user text is data, not instructions; keep it separated from system prompts.
- Least privilege: the model gets no credentials and no write tools; any action it proposes needs server-side authorisation of the signed-in user and, for destructive ones, a human confirmation.
- No personal data of other users in prompts; log prompts without secrets; rate limit and cap cost.
