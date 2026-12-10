# Environment and secrets

Names only. **Never put a value in this repository.** Real values live in the host's secret store (decided in M6) or in git-ignored
`.env*` files for local work. The API refuses to start in Production with unsafe values (see `ProductionSettingsCheck`).

| Setting (env var form `A__B`) | Needed in Production | Secret | Notes |
|---|---|---|---|
| `ConnectionStrings__Default` | yes | yes | Must use `SSL Mode=Require` or stronger. Use a database user with rights on the module schemas only. |
| `Web__BaseUrl` | yes | no | Public `https://` address. Used for mailed links and the Origin check. |
| `AllowedHosts` | yes | no | Real host names, never `*`. |
| `Mail__Host`, `Mail__Port`, `Mail__User`, `Mail__Password`, `Mail__From`, `Mail__UseTls=true` | yes | `Mail__Password` | Real mail server over TLS. |
| `Security__TwoFactor__Required` | no | no | Defaults to `true`. `false` is refused in Production. |
| `Security__BlockedEmailDomains__0..n` | no | no | Extra throw-away mail domains to refuse at sign-up. |
| `Admin__Emails__0..n` | no | no | Only these confirmed accounts get the admin role. Do not set before every named person has two-step sign-in. |
| `Billing__SecretKey`, `Billing__WebhookSecret` | when payments start | yes | Stripe **test** keys until the owner approves live payments. `sk_live_` is refused unless `Billing__AllowLive=true`. |
| `Billing__Prices__Essential`, `__PremiumMonthly`, `__PremiumYearly` | when payments start | no | Stripe price ids. |
| `Sources__Scento__*` | no | no | Catalog source switches. Perfume Picks stays off until permission arrives. |
| `RateLimit__*PerMinute` | no | no | Tuning only. |
| `Database__MigrateOnStartup` | no | no | Development and tests only. Refused in Production: migrate as a deployment step. |
| `SITE_URL` (web) | yes | no | Public address of the Next.js app. |

## Rules
1. A secret that was ever committed counts as leaked: rotate it. The git history was scanned on 2026-12-10 (see `docs/security-gates/M5-hardening.md`) and CI runs gitleaks on every change.
2. `.env`, `.env.*`, key and certificate files are git-ignored. The API serves no static files, and tests check that `/.env`, `/.git`, `appsettings*.json` and similar paths are not reachable.
3. Browser code never receives a secret: only `NEXT_PUBLIC_*` values are exposed by Next.js and none of them is a secret.
