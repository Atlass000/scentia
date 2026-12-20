# Runbook: running Scentia on one server

Target (owner decision 2026-12-11): an Oracle Cloud Always Free VM, Docker, Caddy for HTTPS. Everything is in `infra/prod/`.
Nothing here costs money except the domain name. Real values live only in `infra/prod/.env` and `infra/prod/secrets/` on the server.

## First setup
Opening the accounts (domain, Oracle, Turnstile, Brevo, Stripe test) step by step: `docs/ACCOUNT_SETUP_GUIDE.md`.
1. Create the VM (Ubuntu, Arm), open only ports 80 and 443 (and SSH from your own address) in the cloud firewall and the OS firewall.
2. Point the domain's A record (and `www`) at the VM. Install Docker and git, clone the repo.
3. `infra/prod/init.sh` creates the database TLS certificate, the key-encryption certificate `secrets/dp.pfx` and `.env` with random passwords.
4. Edit `infra/prod/.env`: DOMAIN, mail settings (see ENVIRONMENT.md), Stripe **test** keys when payments are tested.
5. **Back up `secrets/dp.pfx` and `.env` off the server** (password manager). Without the certificate, authenticator secrets and signed links cannot be read.
6. `infra/prod/deploy.sh`

## Deploy a new version
`git pull && infra/prod/deploy.sh`. It builds images tagged with the commit, takes a backup, migrates the database as the owner,
(re)applies the limited `scentia_app` role, starts the stack and waits for `/health`. If the API does not become healthy in 150 s it
goes back to the previous images. Migrations must therefore stay backward compatible (add first, remove in a later release).

After a deploy, run `infra/prod/post-deploy-check.sh https://your-domain`. It reads public pages only and prints PASS or FAIL for: pages and API answer, HTTPS redirect, security headers, no `unsafe-inline` in the CSP, secret paths not served, signed-out `/me` and admin API refused. Fix every FAIL before telling pilot users.

## Backups
- `infra/prod/backup.sh daily` from cron (`0 3 * * *`); keeps the newest 14 dumps in `infra/prod/backups/`.
- Copy the dumps off the server (for example `rclone` to a free cloud drive, or `scp` to your own computer). A backup on the same disk is not a backup.
- **Restore rehearsal** (do it once before launch and after big changes): `infra/prod/restore-test.sh backups/<file>.dump` restores into a throw-away database and prints row counts.
- Real restore: stop `api`, restore into `scentia` with `pg_restore --clean`, start `api`.
- Catalog photos live in the `catalog_photos` Docker volume (`/data/catalog-photos`). They can be fetched again from the stored Commons address, so they are not in the database dump; keep the volume in the VM snapshot, or re-approve is not needed: copy it with `docker run --rm -v scentia-prod_catalog_photos:/d -v $PWD:/b alpine tar czf /b/photos.tgz -C /d .`.

## Monitoring (free)
- Uptime: point a free external monitor (UptimeRobot, Better Stack free) at `https://<domain>/` with e-mail alerts. The API's `/health` is only reachable inside the server (`docker compose ... exec api wget -qO- http://127.0.0.1:8080/health`).
- Logs: `docker compose --env-file infra/prod/.env -f infra/prod/docker-compose.yml logs -f api`. Logs hold no passwords or tokens.
- Disk: `df -h` monthly; Docker images pile up, `docker image prune -f` after deploys.

## Incidents
- Site down: `docker compose ... ps`, then logs. Caddy renews certificates itself; if HTTPS fails check that ports 80/443 are open and DNS is right.
- Suspected leak: rotate `.env` secrets and `dp.pfx`, force everyone to sign in again (change `Security` stamp by rotating the key ring), and tell the affected users within 72 hours (GDPR) / KVKK deadlines.
- Oracle reclaims an idle free VM: restore the latest off-server backup on a new VM with the steps above.

## What is not done yet
Admin e-mails stay empty until every admin has two-step sign-in. Live Stripe stays off. Marketing mail is not sent.

## Staging
Status: **pending: needs the server** (nothing below has been run; the Oracle VM and domain are not open yet).

Plan: a second Docker Compose project on the same free VM, so it costs nothing extra.
- Separate compose project name (`docker compose -p scentia-staging ...`), its own `.env`, its own `secrets/` and its own `dp.pfx`. Never reuse production secrets or certificates.
- Separate subdomain (for example `staging.<domain>`) served by the same Caddy; staging is not indexed and is limited to the owner (basic auth in Caddy).
- Separate database (own volume and own `scentia_app` password); never restore production data into staging unless personal data is removed first (`DATA_PRIVACY.md`).
- Stripe **test** keys only; `Billing:AllowLive` stays false (the API refuses a live key otherwise). Mail goes to a catcher or a test mailbox, never to real users.
- Use it to rehearse `deploy.sh`, rollback and migrations before they reach production.
- Memory on the free VM is limited: stop staging (`docker compose -p scentia-staging down`) when not in use.

The `infra/prod/` staging overlay is built separately; this section describes the intended use.

## Restore drill
Status: **pending: needs the server.** The script `infra/prod/restore-test.sh` exists; no drill has been run on a real server yet.

Run before launch, after big migrations, and at least every quarter.

Checklist:
- [ ] Latest dump exists in `infra/prod/backups/` and is less than 26 hours old.
- [ ] A copy of the dump exists off the server (not on the same disk).
- [ ] `infra/prod/restore-test.sh backups/<file>.dump` finishes without errors.
- [ ] Row counts printed by the script look plausible against production (users, fragrances, subscriptions, audit actions).
- [ ] `secrets/dp.pfx` and `.env` are readable from the off-server copy (password manager).
- [ ] Time taken is written down (target to be set after the first drill).
- [ ] Throw-away database is removed afterwards.

Drill log (fill in after each drill):

| Date | Who | Dump used | Result (pass / fail) | Time taken | Notes and follow-ups |
|---|---|---|---|---|---|
| pending: needs the server | | | | | |
