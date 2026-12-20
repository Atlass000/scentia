# Security gate: Red Team / Blue Team (end of every milestone)

Status: approved by the owner (M1), 2026-12-09. Owner decision: every milestone ends with this gate.

**Honest limit.** No system can be guaranteed leak-free. The goal is layered defense: secure design
(ASVS L2), automated checks on every change, an attack-minded review at every milestone, fast detection
and a tested response. Each layer lowers risk; none removes it. Findings and residual risk are reported
to the owner openly, never hidden.

## Rules of engagement (Red Team)

The Red Team is a role a Claude session plays against **our own code and our own local or staging
environment only**.

- Allowed: reading our code, writing abuse cases and exploit tests that run against a local/CI environment
  (docker compose, test database), dependency and secret scans, static analysis, threat modeling.
- Not allowed: attacking production, third-party services (Stripe, Google, Scento, Perfume Picks, hosting
  provider), other people's systems, denial-of-service or load against anything we do not own, social engineering,
  using real user data. Tests use fake data only.
- Real secrets found are rotated by the owner; they are never copied into reports, issues or logs.

## Procedure

| Step | Who | What |
|---|---|---|
| 1. Scope | Red | List what the milestone added: endpoints, data, permissions, dependencies. Update the threat model (STRIDE per module, `THREAT_MODEL.md` from M2). |
| 2. Attack | Red | Run the checklist below against local/staging; write each successful attack as a failing automated test. |
| 3. Report | Red | One finding per entry: id, severity (Critical/High/Medium/Low/Info), ASVS row, how to reproduce, impact. |
| 4. Fix | Blue | Fix root causes, never patch the test. Add the regression test from step 2, add detection (log/alert) where an attack would be visible. |
| 5. Verify | Red then Blue | Red re-runs every finding; Blue confirms CI is green and ASVS rows moved to `verified` with proof. |
| 6. Gate | Owner | Milestone report lists findings (fixed / accepted / open). **Critical and High must be fixed.** Medium may be accepted by the owner in writing with an expiry date. Low/Info are tracked in `TECH_DEBT.md`. |

## Red Team checklist (every milestone, applicable items)

1. **Authentication and sessions:** brute force and lockout, credential stuffing limits, password reset and verification link abuse (reuse, expiry, enumeration), session fixation, cookie flags, logout, CSRF.
2. **Authorization:** IDOR on every id in a route or body (can user A read/change user B's favorites, history, subscription, referral?), vertical escalation to admin, mass assignment (extra JSON fields), forced browsing, missing policy on a new endpoint (the test suite fails if an endpoint has no explicit policy).
3. **Injection:** SQL (parameterization review of every raw query), XSS (stored, reflected, DOM), command, header, log injection, SSRF in source adapters and any URL we fetch (allow-list hosts, block internal ranges), open redirects.
4. **Business logic:** quota bypass (parallel requests, replay), referral abuse (self-referral, multiple accounts, parallel redemption), plan escalation without payment, webhook forgery and replay, price tampering.
5. **Data exposure:** responses leaking internal fields, verbose errors, PII in logs, public endpoints returning more than documented, caching of private data, backups and exports.
6. **Supply chain and secrets:** dependency vulnerabilities, typosquatting review for new packages, secrets in the repo or history, container image vulnerabilities, CI permissions (least privilege tokens, no secrets to fork PRs).
7. **Configuration:** security headers and CSP, CORS, TLS settings, debug endpoints, default credentials, container runs as non-root, exposed ports.
8. **Abuse and availability (local only):** rate limit and request-size limits verified by tests; expensive queries bounded.
9. **Privacy:** account deletion and export actually remove/return all personal data (check each table).

## Blue Team duties

- Fix with a regression test per finding; prefer removing a class of bug (framework default, shared policy, architecture test) over a one-off patch.
- Detection: security events (failed logins, lockouts, role changes, webhook signature failures, authorization denials) are logged as structured events and alerted from M6.
- Response: `INCIDENT_RESPONSE` runbook (M6): who is told, how secrets are rotated, how sessions are revoked, how users are notified within KVKK/GDPR deadlines (72 hours for authority notification).
- Keep `SECURITY_ASVS.md` honest: a row is `verified` only with a linked test or document.

## Automated layers (run on every PR, see `.github/workflows/security.yml`)

| Layer | Tool | Blocks merge? |
|---|---|---|
| Secret scanning (incl. history) | gitleaks | yes |
| Static analysis | CodeQL (JavaScript/TypeScript and C#) | yes |
| Dependency vulnerabilities | `npm audit` (apps/web), `dotnet list package --vulnerable` and Dependabot | blocking for High/Critical |
| Dependency updates | Dependabot (npm, GitHub Actions; NuGet and Docker from M2) | no (PRs) |
| Container image scan | Trivy on built images | from M2; blocks on High/Critical |
| Architecture tests | NetArchTest (layer and module boundaries) | from M2, yes |
| Authorization test | every endpoint must declare a policy; tests for IDOR on every resource route | from M2, yes |

## ZAP baseline scan (on demand, passive)

`.github/workflows/zap-baseline.yml` runs the OWASP ZAP baseline (passive checks only: headers, cookies, information leaks; it sends
no attack payloads) and uploads `report.html` and `report.json` as the artifact `zap-baseline-report` (kept 14 days).

- Run it: GitHub → Actions → "ZAP baseline" → Run workflow. With the `target` field empty it builds this repository's web app, starts it
  with the mock API on the runner and scans that; no staging is needed. To scan staging, give its https URL (no path).
- Run it before every milestone gate and once against staging before the pilot (F9 section 5).
- It fails only for rules set to `FAIL` in `.zap/rules.tsv` (missing CSP, `X-Content-Type-Options`, anti-clickjacking header). Every other
  finding is a warning to read in the report; add a line with a reason to the rules file when a finding is known and accepted.
- Scope rule: only ever point it at our own localhost or our own staging. The workflow refuses anything that is not a plain https host name;
  that check does not prove ownership, so the person who starts the run is responsible for the target.
- The scan uses the image `ghcr.io/zaproxy/zaproxy:stable` (a moving tag, not pinned by digest); pin it to a digest when the workflow is first run.

GitHub settings the owner should turn on (repository Settings → Code security): secret scanning with push
protection, Dependabot alerts, private vulnerability reporting, branch protection on `main` requiring the CI checks.

## Milestone report format

Each milestone report to the owner includes a "Security gate" section: scope reviewed, attacks tried,
findings table (id, severity, status), what was fixed, what was accepted and why, residual risk in plain language.
