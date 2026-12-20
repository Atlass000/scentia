# F9: pilot and launch of v2

Status: proposal, waiting for owner approval. Date: 2026-12-20. Same gate rules as M7 (`docs/SECURITY_GATE.md`).
F9 adds almost no new features. It proves that everything built in F1-F8 works for real people on a real server, and it decides go or no-go.

## 1. What must be true before real users arrive (launch blockers)

How the owner opens the accounts for B1 to B3 (free tiers, what to copy where): `docs/ACCOUNT_SETUP_GUIDE.md`.

| # | Blocker | Who | Notes |
|---|---|---|---|
| B1 | Server running (Oracle Always Free), domain, HTTPS | owner opens accounts, Claude prepares scripts | M6 checks marked "pending" in `docs/security-gates/M6-infra.md` run here for the first time |
| B2 | E-mail provider (Brevo free tier) and a verified sender domain | owner | sign-up confirmation, password reset and marketing opt-in need real delivery |
| B3 | Cloudflare Turnstile keys | owner | sign-up human check is on in production (`Security:HumanCheck`) |
| B4 | Admin accounts with two-step sign-in | owner | real admin e-mails go into config only after 2FA is set up on the server |
| B5 | Legal review: terms, privacy/KVKK text, user content (F5-h), price display and affiliate disclosure (F7-a) | owner finds a lawyer | draft texts exist; nothing is public until reviewed |
| B6 | Backup and restore drill on the real server | Claude with owner | `RUNBOOK.md`; restore must be tested, not assumed |
| B7 | Data Protection key certificate and production settings check passing | Claude | `ProductionSettingsCheck` refuses to start otherwise |
| B8 | Catalog is not empty: admin runs the v2 migration and sources are approved | owner and Claude | Perfume Picks stays off until permission; Scento on-demand only (`INTEGRATIONS.md`) |

## 2. Pilot

- Closed pilot with an invitation list, not open sign-up. Invitation is a signed link or a code the owner hands out; sign-up without one is refused while the pilot flag is on (`Pilot:InviteRequired`).
- Size: 30 to 50 people. Length: 3 weeks. Languages: Turkish and English.
- Payments stay off in the pilot. Everyone gets the Free plan; a few testers get a Premium grant through the existing referral/grant mechanism. No live payment without owner approval (AGENTS.md rule 6).
- Prices (F7): only hand-typed prices from a few shops that agreed, or none. Nothing is shown as current unless fresh.
- A visible "pilot" notice and a feedback link on every page (a plain mailto, no tracking script).

## 3. What we watch (no new personal data)

- Health and errors: existing logs and `/health`, alerts to the owner's e-mail.
- Product questions answered from counts only: sign-ups, searches per day, favorites, ratings, reviews, reports. No session recording, no third-party analytics.
- Feedback comes by e-mail from testers; the owner decides what is built.

## 4. Go or no-go

Go requires all of:
1. B1 to B8 done and checked on the real server.
2. Red/Blue gate for F9 written: attack tests re-run against the staging server (our own server only), no Critical or High open.
3. Open findings from F5 to F8 triaged: fixed, or accepted by the owner in writing with an expiry date.
4. Backup restore drill passed; an alert fired in a drill and reached the owner.
5. Pilot ended with no data-loss or privacy incident, and the owner's written decision.

No-go means we fix and extend the pilot; nothing is published.

## 5. Independent audit (M7 part)

An independent penetration test costs money, so it is not started without owner approval. Free steps we can do without it: OWASP ZAP baseline scan against staging, dependency and container scans already in CI, and the Red/Blue gate. The owner decides whether to pay for an outside test before public launch or after the pilot.

## 6. Open findings that need an owner decision

- F5: automatic hiding of an item after N reports (proposal: hide at 3 reports from different people, moderator reviews within the day); admin view of hidden items; public collections are not held for review.
- F6: keep or drop the plain average beside the trust-weighted score.
- F7: no verified Turkish feed source; pilot runs without one unless a shop agrees.

## 7. Build work for F9 (small, one PR)

1. Pilot invite flag and invitation links (Identity), with tests (refused without invite, invite used once, expired invite).
2. Pilot notice and feedback link on the web (i18n en/tr).
3. Staging checklist script (`infra/prod`) that runs the post-deploy checks and prints pass or fail.
4. Gate report `docs/security-gates/F9-pilot.md`.

## 8. Order

Code first (section 7), then accounts and server (B1-B4) in one week, then legal review in parallel, then pilot, then go or no-go. Accounts are the last thing the owner opens before the pilot, as agreed on 2026-12-20.
