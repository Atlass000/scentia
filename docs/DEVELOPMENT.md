# Development (new stack)

Local setup for `apps/api`, `apps/web` and `infra`. The old Firebase code (`app/`, `backend/`, `admin/`) is frozen.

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
