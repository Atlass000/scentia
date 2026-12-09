# Rebuild roadmap (M1–M7)

Rule (owner, 2026-12-09): no milestone starts before the previous one is reported and approved,
and open findings are fixed first. Each milestone ends with: audit + quality gate + **Red/Blue security gate (`docs/SECURITY_GATE.md`)** + owner approval. The report to the owner includes the gate's findings.

| M | Output | Exit criteria |
|---|---|---|
| M1 | ADR-013–018, PRD, SYSTEM_ARCHITECTURE, DATA_MODEL_POSTGRES, SECURITY_ASVS (approved 2026-12-09) | owner approves stack, scope, ASVS L2 |
| M2 | Repo skeleton (`apps/api`, `apps/web`, `infra`), CI, docker compose, PostgreSQL + first migrations, Identity (sign-up/in, verification, reset, sessions), threat model, `SECURITY.md` | CI green, auth flows tested, ASVS V6–V8 rows verified |
| M3 | Design system: tokens, Tailwind theme, core components, TR/EN i18n setup, accessibility checks, page layouts | components documented, axe checks pass |
| M4 | Features in slices: Catalog + finder + fragrance pages → favorites/history/plans → Stripe → referrals → admin | each slice has tests and ASVS rows updated |
| M5 | Test and quality: e2e, performance, dependency and container scans, OWASP Top 10 review, load test | quality gates in CI, no open high findings |
| M6 | Production: hosting chosen (ADR-017), deploy pipeline, backups and restore drill, monitoring, runbook, privacy policy/KVKK texts | restore tested, alerts firing in a drill |
| M7 | Independent audit, pilot with real users, go/no-go | audit findings closed or accepted by owner |

First slice order inside M4 (value first): catalog browse and search, because it is the product.
Legacy Firebase code is archived after M4 parity (not before).
