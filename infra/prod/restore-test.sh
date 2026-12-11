#!/usr/bin/env bash
# Restore rehearsal: restores a dump into a throw-away database and counts rows, then drops it.
# Usage: infra/prod/restore-test.sh backups/<file>.dump
set -euo pipefail
cd "$(dirname "$0")"
dump=${1:?give a dump file}
c() { docker compose --env-file .env -f docker-compose.yml exec -T postgres "$@"; }
c psql -U scentia -d postgres -c "DROP DATABASE IF EXISTS restore_test" -c "CREATE DATABASE restore_test"
c pg_restore -U scentia -d restore_test --no-owner < "$dump"
c psql -U scentia -d restore_test -Atc "select 'users', count(*) from identity.\"AspNetUsers\" union all select 'fragrances', count(*) from catalog.fragrances"
c psql -U scentia -d postgres -c "DROP DATABASE restore_test"
echo "restore OK"
