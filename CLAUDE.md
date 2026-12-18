# CLAUDE.md

@AGENTS.md

## Notes for Claude

- The owner, Atlas, writes in Turkish; reply in Turkish unless asked otherwise. Code, commits,
  docs and UI keys stay in English.
- Before building a feature: agree the approach and write a short design in
  `docs/superpowers/specs/`, then a plan in `docs/superpowers/plans/`. Do not start coding a design
  whose status is still "proposal, waiting for owner approval".
- Work in small slices: one spec section or one plan step per session, ending with green checks.
- Run the checks yourself before saying a change is done:
  ```
  cd apps/api && dotnet build -c Release && dotnet test -c Release
  cd apps/web && npm run lint && npm run typecheck && npm run check:i18n && npm run build
  ```
  If a check cannot run in this environment, say which one and why; never report it as passing.
- Claude cloud sessions cannot reach most external hosts (scento.com included). Tests use fake
  sources and never touch the network; do not add tests that do.

## Where the project stands (update when a milestone closes)

- Current plan: `docs/superpowers/plans/2026-12-09-rebuild-roadmap.md` (milestones M1–M7). Every
  milestone ends with audit, quality gate, Red/Blue security gate (`docs/SECURITY_GATE.md`) and the
  owner's approval; no milestone starts before the previous one is approved.
- As of 2026-12-18: gate reports exist up to `docs/security-gates/M6-infra.md`. M6 checks marked
  "pending" need the real server, domain and HTTPS. M7 (independent audit, pilot, go/no-go) is next.
- Approved and merged: the recommendation-engine design (PRs #51, #52) and the payment-provider abstraction
  (PR #55). The 2027 phases F1-F9 run on top of this; each starts with a design in `docs/superpowers/specs/`.
- Before starting work, read the newest gate report for open findings; open findings come first.

## Long-term roadmap (2027, after M7)

The owner's 2027 roadmap ("Scentia Yol Haritası 2027") has phases F1–F9. Do not confuse them with the
rebuild milestones M1–M7 above, or with the M0–M7 stages in the product vision document.

| Phase | Scope | Notes for agents |
|---|---|---|
| F1 | Decisions and engineering base | Mostly covered by M1–M6 (ADR log, CI, threat model, gates, runbook) |
| F2 | Data model v2: fragrance / variant / offer, provenance per field | Scento ToS §22: no wholesale copy into our own catalogue; stays on-demand and cached (`docs/INTEGRATIONS.md`) |
| F3 | Public catalog pages, SEO, search | Search quota stays on the personal finder only (owner decision pending) |
| F4 | Taste profile v2, explainable recommendations | Builds on the recommendation-engine design |
| F5 | Community v1: collections, ratings, reviews, moderation | New personal data: update `docs/DATA_PRIVACY.md` in the same PR |
| F6 | Rankings and trends | Trust-weighted scores; "not enough data" stays visible |
| F7 | Sellers, stores and prices (Turkey first) | Only permitted feeds; stale prices are never shown as current |
| F8 | Natural-language search | Needs a new ADR first: ADR-011 says no LLM for facts |
| F9 | Pilot and launch of v2 | Same gate rules as M7 |

## Stale documents

The Expo/Firebase code is gone (`docs/LEGACY.md`). Lines that still mention Firestore, Cloud Functions,
`backend/` or App Check in `docs/SECURITY_MODEL.md`, `docs/DATA_PRIVACY.md`, `docs/MIGRATION_STRATEGY.md`
and `PROJECT_BRIEF.md` describe the old stack. For the current system trust `AGENTS.md`,
`docs/SYSTEM_ARCHITECTURE.md`, `docs/DATA_MODEL_POSTGRES.md` and `docs/DECISIONS.md` (ADR-013 onward).
If you change one of the stale documents, bring it up to date rather than extending the old text.
