# M2 — Foundation and identity: design

Date: 2026-12-09 · Status: awaiting owner approval · Decisions: ADR-013..019.
Constraint (owner): no paid services. Everything here is free to build and run.

## Goal

A running, tested skeleton of the new system and the first real feature (accounts), built
secure-by-default (ASVS L2), with CI that checks it on every PR and a Red/Blue gate at the end.

## Scope

### Slice A: skeleton and CI
- `apps/api`: .NET solution, shared kernel, Identity module (Domain/Application/Infrastructure/Api projects), unit and integration test projects, architecture tests.
- `apps/web`: Next.js (App Router) + TypeScript + Tailwind, strict TS, ESLint, security headers and CSP, a health page.
- `infra/docker-compose.yml`: PostgreSQL and a local fake mail server (Mailpit); `.env.example`, no secrets in git.
- Dockerfiles for `api` and `web` (non-root, minimal images).
- CI (`.github/workflows`): build, test (PostgreSQL service container), lint and typecheck for the new apps; security workflow extended with CodeQL C#, `dotnet list package --vulnerable`, Trivy image scan.
- Dependabot: NuGet, Docker, GitHub Actions; the frozen legacy dirs (`app/`, `backend/`, `admin/`) are excluded so its major-version PRs stop proposing upgrades that would break code we will retire.

### Slice B: Identity
- Register, e-mail confirmation, login, logout, forgot/reset password, change password, delete account.
- ASP.NET Core Identity with PostgreSQL; Argon2id-compatible strong hashing settings, breached/common-password check (offline list), lockout and per-IP/per-user rate limits.
- Session: HttpOnly + Secure + SameSite cookie, rotation on login, idle and absolute timeout, CSRF protection (antiforgery), no tokens in browser storage.
- Anti-enumeration: same response for existing and unknown e-mails on login/reset/register.
- Audit log of security events (login success/failure, lockout, password change, role change, account deletion).
- Roles: `user`, `admin` (admin granted only by a CLI/seed command, never via API).
- Google sign-in (OAuth code + PKCE) is free and planned for a later slice. **Apple sign-in is dropped for now: it needs a paid Apple Developer account ($99/yr), which conflicts with the no-spend rule.** PRD F-01 is adjusted accordingly.

### Slice C: security artifacts
- `docs/THREAT_MODEL.md` (STRIDE for Identity, web, CI/supply chain), `SECURITY.md` (disclosure policy using GitHub private reporting), ASVS rows V6, V7, V8 (basic), V13 updated with proof links.

### Security gate (Red/Blue, per `SECURITY_GATE.md`)
Attack set for M2: brute force and lockout, enumeration, reset/confirm link reuse and expiry, session fixation and cookie flags, CSRF, mass assignment, IDOR on account endpoints, injection, security headers/CSP, secrets and dependency scans, container hardening. Every successful attack becomes a regression test. Critical/High block M2.

## Out of scope for M2
Catalog, search, billing, referrals, admin UI, design system (M3), production hosting (M6), social login, MFA (designed for, built later).

## Exit criteria
1. `docker compose up` gives a working local stack; README explains setup in under 10 minutes.
2. CI green on the new apps; required checks updated in the ruleset (owner step).
3. All Slice B flows covered by integration tests including the abuse cases above.
4. ASVS rows V6/V7/V8 marked with proof; threat model reviewed.
5. Gate report: findings, fixes, accepted risks, residual risk.

## Risks and honest limits
- **The Claude cloud session cannot install the .NET SDK** (the download host is blocked), so C# cannot be compiled or tested inside it. Plan: small commits, GitHub Actions builds and tests every push (setup-dotnet works there), and I fix by CI output. Slower feedback than local, but it works. Faster alternative: develop on your computer via Remote Control if you have .NET 10/Docker installed.
- Rules/RLS-style safety nets disappear: authorization must be tested per endpoint (policy-per-endpoint test fails the build if one is missing).
- Legacy Firebase code stays frozen but still produces Dependabot/audit noise until archived.
