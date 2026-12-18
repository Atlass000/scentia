# F1 · Decisions and engineering base (design)

Status: **proposal, waiting for owner approval** (the nine decisions only; the engineering items below are safe to build now).
Source: "Scentia Yol Haritası 2027", phase F1 (4-31 Jan 2027). Owner request 2026-12-18: go through F1-F9 in order.

## What already exists (M1-M6)
ADR log (`docs/DECISIONS.md`), CI (`platform.yml`, `security.yml`), threat model, gate reports, runbook, backup and
restore-test scripts, one-server deployment files. F1 does not redo these.

## Decisions to record (ADR-021 to ADR-029)
Each is written as ADR with status "proposed (roadmap recommendation), owner to confirm". Nothing is built on a
proposed ADR that changes data or cost until the owner confirms it.

| ADR | Decision | Recommendation |
|---|---|---|
| 021 | New fragrance concept in v1 | No; v1 recommends real perfumes only (2028 for concepts) |
| 022 | First country | Turkey |
| 023 | Referral vs direct sales | Referral and subscription; direct sales evaluated in 2028 |
| 024 | Languages | tr and en now (decided); Arabic next |
| 025 | Catalog data sources | Scento (written licence confirmation required), editorial content, permitted seller feeds |
| 026 | Community in v1 | Yes, in F5, with moderation |
| 027 | Name, team, budget, delivery | Name Scentia; public launch target Dec 2027; budget stays owner's call (free tiers first) |
| 028 | Business model | Public catalog; quota only on the personal finder and later AI search |
| 029 | 2FA policy | Required for admins; optional for users with passkey (today: required for everyone) |

ADR-028 and ADR-029 change current behaviour (today anonymous search is capped and 2FA is mandatory). They stay proposals
until the owner confirms; F3 and F5 build on them.

## Engineering items built in F1
1. **Observability**: structured JSON logs, OpenTelemetry traces and metrics (ASP.NET Core, HttpClient, EF Core/Npgsql),
   OTLP export switched on by `OpenTelemetry:Endpoint`; optional Sentry error tracking switched on by `Sentry:Dsn`.
   Both are off by default, free-tier friendly, and never log passwords, tokens, e-mail bodies or full request bodies.
2. **Versioning**: `CHANGELOG.md` (Keep a Changelog), semver tag rule in `docs/DEVELOPMENT.md`, v1.0.0 entry for today.
3. **API docs**: OpenAPI document served in Development only and exported to `docs/openapi.json` by a test.
4. **Staging and restore drill**: runbook section and `infra/prod/` staging overlay. Running them needs the server the owner
   has not opened yet, so the gate rows stay "pending".
5. **Threat model**: STRIDE table for identity, payment and admin already in `docs/THREAT_MODEL.md`; review and mark gaps.
6. CLAUDE.md updated with the 2027 roadmap table (owner upload).

## Quality gate (F1)
Decisions written; CI green; observability tests (no secrets in logs, endpoint off by default); Red/Blue report
`docs/security-gates/F1-base.md`. Staging and restore drill "pending: needs server".
Owner approval required before F2 starts.
