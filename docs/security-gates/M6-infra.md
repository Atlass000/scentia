# Security gate M6 (part 1): production infrastructure

Red team / blue team by the same team on our own code and configuration. It is **not** an independent penetration test (that is M7).
Status: code and configuration done and tested locally; the real server, domain and HTTPS are not set up yet, so checks marked "pending" are open.

| # | Attack (red) | Defence (blue) | Evidence |
|---|---|---|---|
| RT-M6-a | Send `X-Forwarded-For: 1.2.3.4` to dodge the per-address limits or the anonymous 3/day quota | The header is believed only from configured proxies (`Proxy:KnownProxies/KnownNetworks`), only the newest hop is taken | `ForwardedHeadersTests` (5 cases, incl. prepended fake address). Verified that the Next.js rewrite passes the header through unchanged, so the chain is Caddy → web → API with one trusted hop |
| RT-M6-b | Steal a database copy or backup and read authenticator secrets / forge signed links | Data-protection keys are encrypted with a certificate that is not in the database; Production refuses to start without it | `KeyEncryptionTests` (keys in the table contain `EncryptedData`, no plain `masterKey`; app still works) |
| RT-M6-c | SQL injection or a bug used to change the schema or rewrite the admin audit log | API runs as `scentia_app`: data access only, no DDL; `admin.actions` is insert-only | Run against a real PostgreSQL: `create table` denied in `identity` and `public`, `delete from admin.actions` denied |
| RT-M6-d | Reach the database or the API directly from the internet | Only Caddy publishes ports (80/443); database and API are on internal networks | compose file reviewed, CI validates `docker compose config` |
| RT-M6-e | Fake Host header | `AllowedHosts=api` (only what the web container sends); Caddy only serves the configured domain | pending real-domain test |
| RT-M6-f | Old personal data kept forever | Daily retention job: history 12 months, anonymous keys 2 days, counters about 2 months, audit IP/browser 12 months, audit events 24 months | `RetentionTests` (expired removed, recent kept, safe to run twice) |
| RT-M6-g | A failed deploy leaves the site broken or the data gone | Backup before every migration; health-gated start with rollback to the previous image | scripts syntax-checked; migrate-only step and role script run for real against PostgreSQL; full deploy on a server is pending |

## Found and fixed while building
- The compose network for the API first had no outbound access (mail, Stripe, sources would have failed): added an `egress` network.
- `AllowedHosts` must contain `api`, because the web container calls the API by that name (documented in ENVIRONMENT.md and compose).
- Self-signed database certificate means `Trust Server Certificate=true`: acceptable only because the database is reachable from the API container alone.

## Open (honest list)
- **M6-a** Real-server checks: HTTPS grade, headers on the real domain, port scan from outside, Caddy certificate renewal, full deploy and rollback rehearsal, restore rehearsal. Needs the VM and domain.
- **M6-b** Backups are not encrypted on disk and the off-server copy is a manual step; use an encrypted destination.
- **M6-c** Oracle can reclaim an idle free VM: restore from the off-server backup (runbook). Move to a small paid VPS before paying customers (owner decision).
- **M6-d** The web container runs read-only with tmpfs for the Next.js cache; confirm on the real server.
- **M6-e** Real mail provider, SPF/DKIM/DMARC, and the live Stripe **test** flow are pending the owner's accounts.
