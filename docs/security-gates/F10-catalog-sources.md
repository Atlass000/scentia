# F10 gate report: catalog growth from open data (backend slice)

Date: 2026-12-20. Scope: `apps/api` (`Scentia.Catalog` staging, sources and nightly job, `Scentia.Admin` review routes, `Scentia.Contracts`). Web screens are a later slice.
Design: `docs/superpowers/specs/2026-12-20-open-data-catalog-growth-design.md` (approved by Atlas 2026-12-20: Wikidata and Commons first, admin approval for every record, attribution on the page).

## What was built
- Port `ICatalogSource` and record `CandidateRecord` (name, brand, year, source, sourceId, licence, author, retrievedAt, optional photo with url, licence, author, sourceUrl). A record has no notes on purpose.
- Staging table `catalog.staging_candidates` and cursor table `catalog.source_sync_state` (migration `CatalogOpenSourceStaging`), plus four nullable photo columns on `catalog.fragrances`.
- Rules (`LicenceRules`, `CandidateRules`): licence allow list CC0, CC BY, CC BY-SA, public domain, ODbL; name and brand required; ids URL-safe; year 1000 to next year; a photo is kept only with an allowed licence, https address, file page address and (CC BY, CC BY-SA) an author, otherwise only the photo is dropped.
- Dedup (`CatalogStaging.IngestAsync`): same source id, same normalised brand and name (accents, case, punctuation, Turkish i), same batch twice, record already in the catalogue (id, v2 search key, alias, source reference). Rejected rows are rejection memory: the same source id or the same text is blocked.
- Admin routes under `/api/v1/admin/catalog-staging` (list, approve, reject). Approve and reject need the admin password again, write the audit log (`staging.approve`, `staging.reject`) and answer 409 for a row that was already decided or whose fragrance now exists.
- Approving creates a catalogue fragrance with the source reference and provenance per field (and `photo`), as a draft in the v2 tables ("not reviewed yet"), no notes. The public fragrance answer carries `photo` (`url`, `author`, `licence`, `sourceUrl`) when a photo exists.
- Adapters `WikidataSource` and `CommonsClient`: one request at a time, 1 second apart, at most 500 records a night, changes since the cursor only, no redirects, 8 MB and 45-second limits, descriptive agent without personal data.
- Nightly job `catalog-source-sync` (a retention-style task): off unless `Catalog:SourceSync:Enabled` is true, writes to staging only, one failing source does not stop the others.

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F10-a | A source sending a non-commercial or unknown licence (CC BY-NC, ND, "all rights reserved", GFDL, empty) | refused and counted as invalid; table test with 19 inputs; a photo with such a licence is dropped, the record stays |
| RT-F10-b | Photo without author, `http`, `javascript:` or no file page | photo dropped; tested |
| RT-F10-c | Hostile JSON (wrong root type, arrays instead of objects, label equal to the item id, foreign host in the item address, absurd year) | parsers return what is safe and skip the rest, never throw; tested with fixtures |
| RT-F10-d | Script or markup in a photographer name | tags are stripped, the rest is plain text and the web app renders it as text; tested |
| RT-F10-e | Injection through the class id or file names in the outbound query | class id must match `Q<digits>`; file names are URL-encoded; a bad id throws; tested |
| RT-F10-f | Visitor, ordinary user or wrong or missing password on the three routes | 401, 403, 403; the existing admin architecture test also walks the routes; tested per route |
| RT-F10-g | Approving or rejecting twice, or approving a row whose fragrance appeared meanwhile | 409, nothing changes; tested |
| RT-F10-h | Re-importing a rejected record under another source id | blocked by normalised text; tested |
| RT-F10-i | The job publishing by itself, or running while off | it writes pending rows only (tested: no fragrance exists afterwards); disabled returns 0 without calling a source; a source labelling rows with another source id is ignored |
| RT-F10-j | One broken source starving the others or leaving half a batch | the broken source is skipped, its cursor is not moved, the others finish; tested |
| RT-F10-k | Tests reaching the network | none do: parsers use fixtures, the source test uses an in-memory handler that fails on an unexpected host |

## Blue team
No new package, cookie, header or anonymous endpoint (the anonymous allow list is unchanged). Three new admin routes under the existing admin policy, rate limit and no-store filter. New outbound calls only from the nightly job, off by default, to `query.wikidata.org` and `commons.wikimedia.org` over https. The agent string names the project and its public repository only. Staging holds no personal data (`docs/DATA_PRIVACY.md` updated).

## Open findings
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F10-a | The Wikidata class id for perfumes (`Catalog:SourceSync:PerfumeClass`, default `Q131746`) and the licences must be checked on wikidata.org and Commons before the job is switched on | Medium | owner or next session checks, then sets `Catalog:SourceSync:Enabled` |
| F10-b | Photos are linked from Commons (a scaled copy), not yet copied to our own storage as design point 4 asks | Medium | next slice; until then the web CSP must allow `upload.wikimedia.org` images or the photo stays unshown |
| F10-c | No web screen for the queue yet; no takedown action that removes a photo and blocks re-import beyond reject and the existing hide | Medium | web slice and a small follow-up |
| F10-d | Open Beauty Facts adapter and admin CSV import are not built | Info | later slices |

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 762 passed (new: licence and rule tables, parsers, source with in-memory handler, staging and dedup, nightly job, admin routes allowed and denied, public photo attribution).
Not run here: web checks (no web change in this slice), a live call to Wikidata or Commons (none by design).
