# F2: Data model v2 and catalog pipeline (design)

Status: proposal, waiting for owner approval (questions answered 2026-12-18). No code until approved.
Phase: F2 of the 2027 roadmap. Depends on F1 (ADR-021 new fragrance concept, ADR-025 data sources).

## Goal

Split today's single `Fragrance` record into a model that can carry several brands, bottlings and sellers,
and record where every field came from. Nothing becomes visible to visitors that a source did not give us.

## Constraints that shape the design

- Scento ToS §22: no wholesale copy into our own catalogue. The catalogue stays on-demand and cached
  (7-day cache, rate limits, attribution), exactly as `docs/INTEGRATIONS.md` says. F2 changes the shape of what
  we store, not how much we pull.
- Perfume Picks stays disconnected. The adapter layer must make adding a source a new class, not a schema change.
- No fabricated content. A field without a source stays empty; the admin screens show "unknown", never a guess.
- Modules reference only `Scentia.Contracts`; the catalog schema stays inside `Scentia.Catalog`.

## Model

| Entity | Meaning | Key fields |
|---|---|---|
| Brand | A house | id (slug), name, country?, status |
| Series | A line inside a brand (optional) | id, brand_id, name |
| Fragrance | The scent concept, independent of bottle | id, brand_id, series_id?, name, year?, family?, gender?, category?, description?, status |
| Variant | A concentration or edition of a fragrance | id, fragrance_id, concentration?, edition?, launch_year?, gtin? |
| Offer | A seller's listing for a variant (filled in F7, table created empty now) | id, variant_id, seller, url, price?, currency?, checked_at |
| Perfumer, Accord, Note links | As today, linked to the fragrance | |
| Provenance | One row per sourced field value | entity, entity_id, field, source, source_id, url, licence, fetched_at, confidence |

Existing ids (`house-slug--name-slug`) stay valid: they become the fragrance id, so favorites, history and links keep working.
Each v1 record becomes one Brand (by house slug), one Fragrance, and one Variant (concentration from v1, or "unspecified").

## Migration (expand, migrate, contract)

1. **Expand:** add new tables beside the old ones. No reads change. Reversible by dropping the new tables.
2. **Migrate:** a one-off, idempotent migration job copies every v1 row into the new tables and writes Provenance from `fragrance_sources`. A record whose source is missing is reported, not invented.
3. **Switch reads:** search, detail, recommender and admin read the new model behind a flag (`Catalog:ModelV2`), with a comparison test that old and new answers match for the whole fixture catalogue.
4. **Contract:** after the owner's approval of the data-quality report, drop the v1 columns in a later migration.

## Ingestion pipeline

`Source adapter` (ScentoAdapter, later others) → `Normaliser` (our note vocabulary, text normaliser) → `Draft` →
admin review → `Published`. Adapters return typed records with their own provenance; they never write to
published tables. The 7-day cache and per-source rate limits stay in the adapter layer.
New records enter as `draft`. Records fetched on demand for a visitor's search appear as drafts in the admin queue,
and are shown to visitors only when the source licence allows it (today's Scento behaviour is unchanged).

## Admin workflow

Status: `draft → in_review → published` (and `hidden`). Admin screens (existing `Scentia.Admin` panel) get a review queue,
a field-level provenance view, and merge of duplicate fragrances. Every status change goes into `admin.actions`.

## Data-quality report

A CLI/endpoint for admins that lists: records without any source, fields with no provenance, duplicate candidates
(same brand and normalised name), unmapped notes, stale cache entries. The F2 gate needs this report to show
zero records without a source.

## Slices

1. Schema expand + entities + EF migration + tests (no reads change).
2. Migration job + data-quality report + comparison tests.
3. Read switch behind the flag (search, detail, recommender, admin).
4. Ingestion pipeline and adapter interface; Scento adapter moved onto it.
5. Admin review workflow (API + web pages, en/tr strings).
6. Contract step and Red/Blue gate report `docs/security-gates/F2-data-model.md`.

## Security and privacy

No new personal data, so `docs/DATA_PRIVACY.md` only changes if a slice adds some. Admin endpoints keep the `admin` policy,
password re-entry for destructive actions, and the append-only audit. Threat-model additions: tampering with provenance
(admin only, audited), draft leakage (drafts never returned by public endpoints; tested), and injection through source text
(existing `SourceExtractor` rules apply to every adapter).

## Owner decisions (2026-12-18)

1. Flankers and limited editions are the same fragrance: they are Variants (edition field) of one Fragrance, not separate fragrances.
2. Drafts fetched on demand may be shown to the searching visitor at once (today's behaviour); they still enter the admin review queue.
3. The duplicate-merge tool is part of F2 (slice 5).

## F2 gate

All v1 records exist in the new model; no record without a source; comparison tests green; data-quality report reviewed;
Red/Blue report with no open Critical/High; owner approval.
