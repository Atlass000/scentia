# Development (new stack)

Local setup for `apps/api`, `apps/web` and `infra`. The old Firebase code was removed (`docs/LEGACY.md`).

## Needed
- .NET SDK 10 (LTS), Node.js 22+, Docker (with Compose)

## Start
```
cp infra/.env.example infra/.env         # then change the password
docker compose --env-file infra/.env -f infra/docker-compose.yml up -d   # PostgreSQL + local mail catcher

cd apps/api && dotnet run --project src/Scentia.Api        # API, see /health
cd apps/web && npm install && npm run dev                   # web on http://localhost:3000
```
Mail sent by the API in development shows up at http://127.0.0.1:8025 (Mailpit).

## Check before pushing
```
cd apps/api && dotnet build -c Release && dotnet test -c Release
cd apps/web && npm run lint && npm run typecheck && npm run build
```

## Rules
- No secrets in git: `infra/.env` and any `.env*` are ignored; CI uses `infra/.env.example`.
- Every change goes through a PR; CI (`platform.yml`, `security.yml`) must be green.
- Security rules and the Red/Blue gate: `docs/SECURITY_ASVS.md`, `docs/SECURITY_GATE.md`.

## Versioning
- Semantic versioning, tags `vMAJOR.MINOR.PATCH` on `main` (for example `v1.0.0`). MAJOR for breaking API or data changes, MINOR for new features, PATCH for fixes.
- One release note per roadmap phase: each phase (F1, F2, ...) ends with a tag and a matching entry in `CHANGELOG.md` (Keep a Changelog sections: Added, Changed, Fixed, Security).
- Add entries under `[Unreleased]` in the PR that makes the change; move them under the new version when the tag is created.
- Only the owner approves a release; the tag is created after CI is green on `main`.
