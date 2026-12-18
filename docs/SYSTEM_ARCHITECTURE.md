# System architecture

Status: approved by the owner (M1), 2026-12-09. Decisions: ADR-013 to ADR-018.
Merges TECH_STACK, DATA_FLOW and MODULE_BOUNDARIES.

## Stack

| Layer | Choice | Why |
|---|---|---|
| Web | Next.js (App Router) + TypeScript + Tailwind CSS | SSR/SEO for public pages, one language for UI |
| API | C# on ASP.NET Core (.NET LTS), minimal APIs or controllers | typed, fast, strong security defaults |
| Database | PostgreSQL | relational model fits catalog, billing and referrals; full-text and JSONB where useful |
| Data access | EF Core with migrations (Dapper only for measured hot queries) | reviewable schema history |
| Infra | Docker; docker compose locally | same containers everywhere |
| AI/ML | Python service only when needed | not in the first releases |
| Security | OWASP ASVS L2 | `SECURITY_ASVS.md` |

## Context

```mermaid
flowchart LR
  U[Browser] --> W[Next.js web]
  W -->|HTTPS, session cookie| A[ASP.NET Core API]
  A --> P[(PostgreSQL)]
  A --> S[Stripe]
  A --> E[E-mail provider]
  A --> D[Scento / Perfume Picks]
  G[Google / Apple sign-in] --> A
```

The browser talks only to the web app; the web app calls the API server-side or through
same-site routes (BFF), so the session cookie is HttpOnly and there is no CORS surface for tokens.

## Modules (modular monolith)

| Module | Owns | Public interface (to other modules) |
|---|---|---|
| Identity | users, credentials, external logins, sessions, roles | `ICurrentUser`, `IUserDirectory` |
| Catalog | fragrances, notes, sources, submissions, search/rank, source adapters, refresh job | `ICatalogQueries`, `ICatalogCommands` |
| Billing | plans, subscriptions, Stripe events, usage counters and limits | `IPlanPolicy`, `IUsageMeter` |
| Referrals | codes, redemptions | `IReferralService` (calls Billing to grant days) |
| Admin | back-office use cases only; no tables of its own | composes the other modules' interfaces |

Rules: a module reads another's data only through its public interface; each module has its own
PostgreSQL schema; cross-module calls are in-process; architecture tests (NetArchTest) fail the
build if Domain depends on Infrastructure or a module reaches into another's internals.

Layers per module: **Domain** (entities, pure rules; no framework) → **Application** (use cases,
interfaces, validation) → **Infrastructure** (EF Core, HTTP clients, Stripe) ← **Api** (endpoints, auth policies).
The pure logic of the Firebase version (note normalization, merge, rank, referral eligibility,
Stripe plan mapping) ports into the Domain layers with its tests as the behaviour specification.

## Repository layout (target)

```
apps/web/            Next.js
apps/api/            ASP.NET Core solution (src/<Module>.{Domain,Application,Infrastructure}, Api, tests)
docs/                as today
infra/               docker-compose.yml, Dockerfiles, deployment manifests (once hosting is chosen)
.github/workflows/   CI: build, test, lint, dependency + container scan, SAST
(legacy Firebase code removed, see docs/LEGACY.md)
```

Not created: `packages/` (add `packages/api-client` generated from OpenAPI only when needed),
Prisma/SQL schema folders (EF Core migrations are the schema), separate `security/` or `monitoring/`
folders (policies live in `docs/`, monitoring config in `infra/`).

## Key flows

1. **Search.** Web → `POST /api/search` (auth optional; visitors limited to 3 a month per browser plus a per-address daily backstop, ADR-030) → Billing checks the quota and
   charges it → Catalog ranks local records; if few, asks source adapters (≤ 6 calls, 7-day cache) → merge and save → results. A failed search refunds the quota.
2. **Subscribe.** Web → API creates Stripe Checkout session for an allow-listed price → Stripe → webhook
   (signature checked, idempotent by event id) → Billing updates the plan.
3. **Referral.** New user redeems a code → one transaction grants days to both sides.
4. **Delete account.** API deletes or anonymizes the user's data in all modules in one transaction and cancels the Stripe subscription.

## API conventions

REST + JSON, OpenAPI 3.1 generated from code, versioned under `/api/v1`, RFC 9457 problem details for errors,
server-side validation on every input, authorization policy on every endpoint (deny by default),
rate limiting per user and per IP, idempotency keys on payment-related writes.

## Quality and operations

Tests: unit (Domain), integration (API + real PostgreSQL via Testcontainers), contract tests for
sources (outside PR CI, as ADR-012), a few Playwright end-to-end flows. Observability: structured logs
(Serilog), OpenTelemetry traces and metrics, error tracking, `/health` endpoints. Secrets only in the host's
secret store; never in the repository. Backups: daily managed backups, restore drill before launch.
