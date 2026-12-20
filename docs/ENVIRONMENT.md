# Environment and secrets

Names only. **Never put a value in this repository.** Real values live in the host's secret store (decided in M6) or in git-ignored
`.env*` files for local work. The API refuses to start in Production with unsafe values (see `ProductionSettingsCheck`).

| Setting (env var form `A__B`) | Needed in Production | Secret | Notes |
|---|---|---|---|
| `ConnectionStrings__Default` | yes | yes | Must use `SSL Mode=Require` or stronger. Use a database user with rights on the module schemas only. |
| `Web__BaseUrl` | yes | no | Public `https://` address. Used for mailed links and the Origin check. |
| `AllowedHosts` | yes | no | Real host names, never `*`. |
| `Mail__Host`, `Mail__Port`, `Mail__User`, `Mail__Password`, `Mail__From`, `Mail__UseTls=true` | yes | `Mail__Password` | Real mail server over TLS. |
| `DataProtection__CertificatePath`, `DataProtection__CertificatePassword` | yes | `CertificatePassword` | PKCS#12 file that encrypts the data-protection keys in the database. Create once (`openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj /CN=scentia-keys` then `openssl pkcs12 -export`), keep it off the database host's backups, and back it up separately: without it sealed values cannot be read. |
| `Security__HumanCheck__SecretKey` | yes | yes | Cloudflare Turnstile secret key (free). Sign-up is refused without a valid token. `Security__HumanCheck__Enabled=false` is for tests only and is refused in Production. The web container needs `TURNSTILE_SITE_KEY` (public site key, read at run time). Development uses Cloudflare's published always-pass test keys. |
| `Security__BreachCheck__Enabled` | no (default true) | no | Asks api.pwnedpasswords.com whether a new password is known from breaches; only a 5-character hash prefix is sent. Lookup failure accepts the password. The api container needs outbound access to that host. |
| `Proxy__KnownProxies__0..n`, `Proxy__KnownNetworks__0..n` | behind a proxy | no | Addresses (or CIDR such as `172.16.0.0/12` for the docker network) of the reverse proxy. Only from these is `X-Forwarded-For` believed. Without them the header is ignored and every client looks like the proxy. |
| `Security__TwoFactor__Required` | no | no | Defaults to `true`. `false` is refused in Production. |
| `Security__BlockedEmailDomains__0..n` | no | no | Extra throw-away mail domains to refuse at sign-up. |
| `Admin__Emails__0..n` | no | no | Only these confirmed accounts get the admin role. Do not set before every named person has two-step sign-in. |
| `Billing__SecretKey`, `Billing__WebhookSecret` | when payments start | yes | Stripe **test** keys until the owner approves live payments. `sk_live_` is refused unless `Billing__AllowLive=true`. |
| `Billing__Prices__Essential`, `__PremiumMonthly`, `__PremiumYearly` | when payments start | no | Stripe price ids. |
| `Sources__Scento__*` | no | no | Catalog source switches. Perfume Picks stays off until permission arrives. |
| `RateLimit__*PerMinute` | no | no | Tuning only. |
| `Database__MigrateOnly` | deploy step | no | With `Database__MigrateOnStartup=true`: apply migrations and exit (used by `infra/prod/deploy.sh` as the database owner). |
| `OpenTelemetry__Endpoint` | no | no | Base URL of an OTLP/HTTP collector (for example `http://otel-collector:4318`). Empty (default) = no traces or metrics are exported. On: ASP.NET Core, HttpClient and Npgsql/EF Core traces and metrics; `/health` is not traced. Credentials for a hosted collector go in the standard `OTEL_EXPORTER_OTLP_HEADERS` variable (secret). |
| `Sentry__Dsn` | no | yes | Sentry error tracking. Empty (default) = off. Events are scrubbed: no request bodies, `Cookie`/`Authorization` headers, query strings or e-mail addresses; no personal data by default, no performance sampling. |
| `Catalog__ModelV2` | no | no | F2 read switch, default `false`. When `true`, name, year, family, gender, category, description, house and review status come from the v2 catalog tables where a v2 row exists. Turn on only after the v1 to v2 migration and a clean data-quality report. |
| `Retention__Enabled` | no | no | Daily cleanup job, default on. |
| `Feeds__Enabled` | no | no | Hourly price feed reader (F7), default on; does nothing until an admin sets a feed for a shop. |
| `Prices__HistoryEnabled` | no | no | Shows the price history block (lowest and highest in the last 30 and 90 days among prices we saw) in the offers box (F7), default **off**. Switch on only after the lawyer review and written yes from the shops; points are stored for a shop only when an admin has allowed it for that shop. |
| `Database__MigrateOnStartup` | no | no | Development and tests only. Refused in Production: migrate as a deployment step. |
| `SITE_URL` (web) | yes | no | Public address of the Next.js app. |

Logs: outside Development the API writes one JSON object per line to the console (request lines carry method, path, status and time only, never query string, headers or body). Telemetry and Sentry settings are optional and never checked as required by `ProductionSettingsCheck`; a value that is set must be a well-formed URL.

## Rules
1. A secret that was ever committed counts as leaked: rotate it. The git history was scanned on 2026-12-10 (see `docs/security-gates/M5-hardening.md`) and CI runs gitleaks on every change.
2. `.env`, `.env.*`, key and certificate files are git-ignored. The API serves no static files, and tests check that `/.env`, `/.git`, `appsettings*.json` and similar paths are not reachable.
3. Browser code never receives a secret: only `NEXT_PUBLIC_*` values are exposed by Next.js and none of them is a secret.

## Community moderation (F5)

- `Community:HeldReviews` (default 3, 0 switches the hold off): the first this many approved public items of an account (published reviews and approved public collections together) wait for a moderator before they go live.
- `Community:AutoHideReports` (default 3, 0 switches it off): reports from this many different accounts hide a review or collection until a moderator restores it.
- `Community:ReporterMinAgeDays` (default 7): only reporters whose account is at least this old count towards hiding.

## Closed pilot (F9)

- `Pilot:InviteRequired` (default false). When true, sign-up needs a one-time invitation code made by an admin on `/admin/invitations`.
  Switch it off to open sign-up again; no code change is needed. `GET /api/v1/auth/pilot` tells the web app whether to ask for a code.
- `Pilot__FeedbackEmail` (default empty). One e-mail address; when set, the pilot note in the footer shows a "Send feedback" mailto link. `GET /api/v1/auth/pilot` returns it as `feedbackEmail`; a value that is not a single plain address is ignored. Keep the address in the server environment, never in git.

On the production server (`infra/prod`) these come from `.env`: `PILOT_INVITE_REQUIRED`, `PILOT_FEEDBACK_EMAIL`, `ADMIN_EMAIL_0..2` (see `infra/prod/.env.example`). `docker-compose.yml` passes them to the API as `Pilot__InviteRequired`, `Pilot__FeedbackEmail` and `Admin__Emails__0..2`; empty values are ignored.
