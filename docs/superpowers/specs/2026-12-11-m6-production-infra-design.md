# M6 design: production infrastructure

Status: proposal, waiting for owner approval. Rule: nothing paid without the owner's explicit approval (ADR-017).
Provider facts below come from public comparison pages read on 2026-12-11 and must be re-checked on the provider's
own pricing page before anything is signed up for.

## Goals
Run Scentia for real users with: HTTPS, secrets in a host store, migrations as a deploy step, backups, monitoring,
and every open M5/M4 item that touches production closed.

## Work items (in order)
1. **Forwarded headers.** Trust the proxy's `X-Forwarded-For/Proto` only from configured proxy addresses, so the
   anonymous 3/day quota and rate limits use the real client IP. Tests with spoofed headers.
2. **Data Protection key encryption (M5-b).** Keys in PostgreSQL are encrypted at rest with a certificate/key from
   the secret store; startup check in Production.
3. **Retention job.** Scheduled cleanup: search history beyond 12 months, expired tokens, old audit IP data per
   `docs/DATA_PRIVACY.md`. Runs inside the API (hosted service with a DB advisory lock so only one instance runs it).
4. **Deploy pipeline.** Image build already exists; add a manual-approval deploy workflow, migration step
   (`dotnet ef migrations bundle`), health check gate, rollback by previous image tag.
5. **Backups and restore test.** Daily DB dump, restore rehearsed once and written down in `docs/RUNBOOK.md`.
6. **Monitoring.** Uptime check on `/health`, structured logs without personal data, error alerts by e-mail.
7. **Mail.** Real SMTP provider over TLS (SPF/DKIM/DMARC on the sending domain). Marketing mail only after the
   unsubscribe flow is verified end to end with the provider.
8. **Stripe test mode, for real.** Owner opens a free Stripe account; webhook endpoint pointed at the deployed API;
   end-to-end test of checkout, renewal, cancel, past_due. Live mode stays off (`Billing:AllowLive=false`).
9. **Live-source check** for the C# Scento adapter (replaces the removed contract tests), weekly.
10. **Red/Blue gate for M6** (infrastructure: exposed ports, headers on the real domain, TLS config, secrets).

## Hosting options (owner decision needed)
| Option | Cost | Fits | Catch |
|---|---|---|---|
| A. Oracle Cloud Always Free VM (Arm, up to 12 GB) running our docker compose + Caddy for TLS | $0 | Always on, API + web + PostgreSQL on one VM | We manage OS updates, firewall, backups; account needs a card for identity check; Oracle can reclaim idle free VMs |
| B. Fly.io (API + web) + free-tier Postgres elsewhere | about $5+/mo | Easy deploys | Card required; no free managed Postgres; not free in practice |
| C. Sleeping free tiers (Render/Railway/Koyeb) + free Postgres (Neon/Supabase) | $0 | Good for a closed pilot | Cold starts of up to ~1 min, free DBs expire or pause, not suitable for paying users |
| D. Small paid VPS (about $5/mo) | about $5/mo | Same as A, more reliable | Needs owner approval of the cost |

Vercel's free Hobby plan is for non-commercial use, so it is not an option for a subscription product.

**Recommendation:** A for the pilot (free, always on, same Docker images as CI), and re-evaluate D before real
paying users, since a reclaimed free VM would mean downtime. Domain name: needed for HTTPS and mail (about
$10/year; owner approval needed, no free option is acceptable for SPF/DKIM trust).

## Mail options (all free tiers, SMTP, need a verified domain)
Brevo 300/day, Resend 100/day, Mailgun 100/day, Mailjet 200/day. 100-300/day is enough for a pilot
(confirmation and reset mails). **Recommendation:** Brevo (highest daily limit, SMTP). Marketing mail is a later,
separate decision.

## Owner tasks
- Choose hosting (A/B/C/D) and approve a domain purchase if any.
- Open a free Stripe account (test mode only).
- Send the Perfume Picks permission e-mail.

## Out of scope for M6
Live payments, native apps, Perfume Picks connection, human-check/CAPTCHA (M7 decision with data from the pilot).
