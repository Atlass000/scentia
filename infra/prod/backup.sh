#!/usr/bin/env bash
# Database backup: a compressed custom-format dump in infra/prod/backups, newest 14 kept.
# Run by deploy.sh, and daily from cron:  0 3 * * *  /path/to/infra/prod/backup.sh daily
# Copy the files off the server too (see docs/RUNBOOK.md). The key certificate secrets/dp.pfx is NOT in the dump.
set -euo pipefail
cd "$(dirname "$0")"
umask 077
mkdir -p backups
label=${1:-manual}
file="backups/scentia-$(date -u +%Y%m%dT%H%M%SZ)-$label.dump"
docker compose --env-file .env -f docker-compose.yml exec -T postgres pg_dump -U scentia -d scentia -Fc > "$file"
[ -s "$file" ] || { echo "backup is empty"; rm -f "$file"; exit 1; }
ls -1t backups/*.dump | tail -n +15 | xargs -r rm --
echo "backup: $file"
