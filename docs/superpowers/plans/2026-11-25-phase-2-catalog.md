# Phase 2 — Fragrance catalog: implementation plan

Design: `docs/superpowers/specs/2026-11-25-phase-2-catalog-design.md` (approved 2026-11-25).
Branch: `phase-2-catalog` (on top of `phase-1-security`). TDD for every pure module.

1. **Note vocabulary + normalization** — `catalog/notes.ts` (seed vocabulary: id, en/tr names,
   aliases, family), `catalog/normalize.ts` (note → id, slugs, house aliases, text cleanup) + tests.
2. **Catalog model, merge, rank** — `catalog/types.ts`, `catalog/merge.ts`, `catalog/rank.ts` + tests.
3. **Source adapters** — `catalog/sources/{types,http,scento,perfumePicks}.ts`; defensive zod
   parsing; fixture-based tests; `test:contract` suite + weekly/manual GitHub workflow that saves
   real responses as artifacts.
4. **Server functions** — `searchFragrances` (catalog → sources → merge/upsert → rank),
   `sourceCache`, `refreshCatalog` (weekly), `approveSubmission`; remove `findFragrances`;
   seed the `notes` collection via `seedNotes` (admin-only callable).
5. **Rules** — `catalog`, `notes` public read; `catalogSubmissions` owner create/read, admin
   manage; `sourceCache` server-only. Tests first.
6. **App** — catalog `Fragrance` type; finder reads the note vocabulary and calls
   `searchFragrances`; intensity/season hidden until phase 3; source attribution on card and
   detail; favorites store `catalogId` (+ legacy flag); "suggest a fragrance" screen; limit texts.
7. **Admin** — catalog page lists real records + sources, hide/unhide; submissions page.
8. **Docs** — DATABASE_SCHEMA, INTEGRATIONS, GLOSSARY, MIGRATION_STRATEGY, DECISIONS
   (ADR-010…), outreach email drafts.
9. **Verify & ship** — typecheck ×3, unit + rules tests in CI, contract run, PR against
   `phase-1-security`.
