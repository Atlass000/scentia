#!/usr/bin/env bash
# One-time setup on the server: creates infra/prod/secrets (git-ignored) with the database TLS certificate and the
# certificate that encrypts the data-protection keys, and a .env with random passwords if there is none yet.
# Back up secrets/dp.pfx separately (not next to the database backups): without it sealed values cannot be read.
set -euo pipefail
cd "$(dirname "$0")"
umask 077
mkdir -p secrets/tls

if [ ! -f secrets/tls/server.key ]; then
  openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=postgres" \
    -keyout secrets/tls/server.key -out secrets/tls/server.crt
  sudo chown -R 70:70 secrets/tls   # uid of "postgres" in the alpine image
  sudo chmod 600 secrets/tls/server.key
fi

if [ ! -f .env ]; then
  cp .env.example .env
  rand() { openssl rand -base64 36 | tr -d '/+=\n' | cut -c1-40; }
  sed -i "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(rand)|; s|^APP_DB_PASSWORD=.*|APP_DB_PASSWORD=$(rand)|; s|^DP_CERT_PASSWORD=.*|DP_CERT_PASSWORD=$(rand)|" .env
  echo "Created .env with random passwords. Fill in DOMAIN, MAIL_* and (test) BILLING_* before deploying."
fi

if [ ! -f secrets/dp.pfx ]; then
  # shellcheck disable=SC1091
  pass=$(grep '^DP_CERT_PASSWORD=' .env | cut -d= -f2-)
  openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=scentia-keys" \
    -keyout secrets/dp.key -out secrets/dp.crt
  openssl pkcs12 -export -inkey secrets/dp.key -in secrets/dp.crt -out secrets/dp.pfx -passout "pass:$pass"
  rm secrets/dp.key secrets/dp.crt
  chmod 644 secrets/dp.pfx   # read by the non-root API user inside the container; protected by its password
  echo "Created secrets/dp.pfx. BACK IT UP somewhere other than this server's database backups."
fi
