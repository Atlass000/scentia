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

## UI/UX and frontend work

- Use the `ui-ux-pro-max` skill (`.claude/skills/ui-ux-pro-max`, official nextlevelbuilder package, v2.15.0) for every UI, UX
  and frontend task: new pages, components, layout, typography, colour, motion and accessibility reviews. Read its `SKILL.md`
  first; its search tool is `python3 .claude/skills/ui-ux-pro-max/scripts/search.py "<query>" --domain <style|color|typography|ux|chart> -n 3`
  (`--design-system -p Scentia` builds a full suggestion). Python 3 is the only dependency.
- The skill advises, it does not decide. Scentia's design identity wins over any suggestion from it: dark editorial look, Bodoni Moda,
  palette and motion rules in `docs/superpowers/specs/2026-12-18-dark-editorial-redesign-design.md` and the owner's DESIGN.md.
  Do not change that identity, the CSP (no inline styles), the i18n layer or the module architecture because of a skill result.
- Use it for ideas, UX guideline checks and accessibility checks; keep contrast at least 4.5:1, touch targets at least 44px, and
  reduced-motion support.
- The skill's other folders (`brand`, `design`, `design-system`, `slides`, `banner-design`, `ui-styling`) came with the package.
  Do not run its scripts that fetch from the network or add packages (`fetch-background.py`, `shadcn_add.py`) without the owner's approval.

## More skills (added 2026-12-20 at the owner's request)

Only the text parts (SKILL.md and reference files) of these third-party skills are vendored, under `.claude/skills/`, each with its licence.
Their scripts, hooks, installers, browser extensions and telemetry were NOT copied and must not be added without the owner's approval.
Steps in a skill that say to run one of those scripts are skipped; use the rest of the skill.

- `impeccable` (Apache-2.0, pbakaus/impeccable): design direction, critique and polish of the website. Use it with `ui-ux-pro-max` and
  `taste-skill` for every design task. Where they disagree, Scentia's own identity wins (dark editorial look, Bodoni Moda, the redesign spec, no inline
  styles because of the CSP, i18n, contrast 4.5:1, touch targets 44px, reduced motion). If a skill says "the brief wins", the brief is this repo's design spec.
- `taste-skill` and `taste-copywriting` (MIT, Leonxlnx/taste-skill): taste checks for layout, imagery and plain wording of website text.
- `caveman`, `caveman-commit`, `caveman-review` (MIT, JuliusBrussee/caveman): terse voice. Use it for commit messages, code review notes and
  internal working notes. Messages to the owner stay in readable Turkish sentences unless he asks for caveman there.
- Not added: `gstack` (hundreds of scripts, telemetry and brain sync) and the Codex CLI (needs an OpenAI login and may cost money); both wait for the owner's decision.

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

The Expo/Firebase code is gone (`docs/LEGACY.md`). On 2026-12-20 `docs/SECURITY_MODEL.md`, `docs/DATA_PRIVACY.md`,
`docs/MIGRATION_STRATEGY.md` and `PROJECT_BRIEF.md` were brought up to date for the current system, so they can be trusted again.
`docs/DATABASE_SCHEMA.md` (Firestore) is marked as history; use `docs/DATA_MODEL_POSTGRES.md` and the EF Core migrations instead.
Older ADRs (ADR-001 to ADR-012) still name Firebase in places; ADR-013 onward replaces them. If a document starts to mention
Firestore, Cloud Functions, `backend/` or App Check as current, fix it instead of extending the old text.
