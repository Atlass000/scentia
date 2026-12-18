# F2 gate report: data model v2 and catalog pipeline

Date: 2026-12-18. Scope: `apps/api` (Scentia.Catalog, Scentia.Admin, Scentia.Contracts). Design: `docs/superpowers/specs/2026-12-18-f2-data-model-v2-design.md`.

## What was built
Expand step (new tables, migrations `CatalogModelV2`, `CatalogReviewAndAliases`), idempotent v1 to v2 migration with provenance, data-quality report,
read switch `Catalog:ModelV2` (overlay store), ingestion that writes v2 drafts with provenance, review workflow (draft, in_review, published, hidden),
merge of duplicates with id aliases. All admin endpoints sit under `/api/v1/admin` (admin policy, rate limit, no-store, audit).

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F2-a | Anonymous or normal user calls review, merge, quality or migrate endpoints | Covered by the architecture test (every `/api/v1/admin` route needs the admin policy); no route outside the group |
| RT-F2-b | Illegal status jumps (draft to published, published to draft, unknown status) | Rejected, 409, tested |
| RT-F2-c | Merge a record into itself, into a missing record, or chain merges | Self: 400; missing: 404; target that is itself an alias: 409; earlier aliases are re-pointed |
| RT-F2-d | Draft or hidden records leaking through public reads | Overlay hides `hidden` records from search, detail and recommendations; drafts are shown by owner decision (on-demand fetch), with attribution |
| RT-F2-e | Ids in admin routes carrying SQL or path tricks | Same `ValidId` filter as other admin routes; all queries are parameterised EF |
| RT-F2-f | Migration run twice or in parallel | Second run adds nothing (tested); rows that exist are never overwritten, so admin edits survive |
| RT-F2-g | Invented data | A record with no source gets no provenance and is listed in the report instead |

## Blue team
Audit rows for migrate, status change and merge (`admin.actions`); transaction around merge; no new personal data (`DATA_PRIVACY.md` unchanged).

## Checks
`dotnet build -c Release`: 0 warnings, 0 errors. `dotnet test -c Release`: 391 passed, 0 failed (13 new F2 tests). Web: `npm run lint`, `tsc --noEmit`, `check:i18n`, `npm run build` all pass; the e2e suite was not run locally for the new page.

## Open
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F2-a | Admin page `/admin/review` (queue by status, status buttons, merge form, quality report; en and tr). A per-field provenance view is not built yet | Low | later, with F5 moderation screens |
| F2-b | Contract step (drop v1 columns) not done; waits for a clean data-quality report on the real database | Medium | after the pilot database exists |
| F2-c | Perfumers, notes and accords are still read from v1 tables | Low | moved at the contract step |
| F2-d | Fixed: the admin edit form now also updates the v2 row, so an edit is not hidden when `Catalog:ModelV2` is on | Closed | tested |

No Critical or High findings.
