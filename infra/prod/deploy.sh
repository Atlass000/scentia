#!/usr/bin/env bash
# Deploys the current checkout: build images tagged with the git commit, migrate, start, wait for /health,
# and go back to the previous tag if the new version does not become healthy.
# Usage (on the server, after `git pull`): infra/prod/deploy.sh
set -euo pipefail
cd "$(dirname "$0")"
[ -f .env ] || { echo "Run init.sh first"; exit 1; }

compose() { docker compose --env-file .env -f docker-compose.yml "$@"; }
export TAG
TAG=$(git rev-parse --short HEAD)
PREVIOUS=$(docker inspect --format '{{index .Config.Image}}' scentia-prod-api-1 2>/dev/null | sed 's/.*://' || true)

echo "== Build $TAG"
compose build

echo "== Back up before migrating"
./backup.sh pre-deploy-"$TAG"

echo "== Start database and migrate"
compose up -d postgres
compose --profile migrate run --rm migrate
set -a; . ./.env; set +a
compose exec -T postgres psql -U scentia -d scentia -v ON_ERROR_STOP=1 -v app_password="$APP_DB_PASSWORD" < db-roles.sql

echo "== Start"
compose up -d --remove-orphans

for i in $(seq 1 30); do
  if [ "$(docker inspect --format '{{.State.Health.Status}}' scentia-prod-api-1 2>/dev/null)" = "healthy" ]; then
    echo "== Healthy: $TAG"
    exit 0
  fi
  sleep 5
done

echo "!! Not healthy after 150 s"
compose logs --tail 80 api || true
if [ -n "$PREVIOUS" ] && [ "$PREVIOUS" != "$TAG" ]; then
  echo "== Rolling back to $PREVIOUS (the database was migrated forward; migrations must stay backward compatible)"
  TAG=$PREVIOUS compose up -d --no-build api web
fi
exit 1
