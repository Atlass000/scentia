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
| F10-b | ~~Photos are linked from Commons, not copied~~ | Medium | Closed by the photo storage slice (below): approved photos are downloaded once and served from our own endpoint; the CSP is unchanged (`img-src 'self'`) |
| F10-c | No web screen for the queue yet; no takedown action that removes a photo and blocks re-import beyond reject and the existing hide | Medium | web slice and a small follow-up |
| F10-d | Open Beauty Facts adapter and admin CSV import | Closed | built in the follow-up slice below |
| F10-e | The Open Beauty Facts query parameters (`sort_by=last_modified_t`, `last_modified_t=>`) and the barcode and image fields are written from the public docs, not tried live | Medium | check once on the live API before listing `obf` in `Catalog:SourceSync:Sources`; the adapter filters by date itself and the staging dedup absorbs repeats |
| F10-f | A CSV `permission` row rests on the admin's own statement; the written permission itself lives outside the system | Low | keep the sender's mail with the label; the audit log shows who ticked the confirmation and when |

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 762 passed (new: licence and rule tables, parsers, source with in-memory handler, staging and dedup, nightly job, admin routes allowed and denied, public photo attribution).
Not run here: web checks (no web change in this slice), a live call to Wikidata or Commons (none by design).

## Follow-up slice: Open Beauty Facts adapter and admin CSV import

Date: 2026-12-20. Scope: `Scentia.Catalog` (`OpenBeautyFactsSource`, `CsvCatalogImport`, `CatalogStaging.ImportCsvAsync`), `Scentia.Admin` (route `POST /api/v1/admin/catalog-staging/import`, audit action `staging.import`), `Scentia.Contracts` (`ICatalogStaging.ImportCsvAsync`), `RequestLimitsMiddleware`, web form on `/admin/catalog-staging`.

### What was built
- `OpenBeautyFactsSource` (`obf`): perfume category, ODbL data, CC BY-SA front image with uploader and product page, no year, no notes; shares the gate (1 request per second), no redirects, 8 MB and 45-second limits, same agent. Off unless listed: new `Catalog:SourceSync:Sources` (unset means Wikidata only); the nightly job skips unlisted sources.
- CSV import: multipart upload, 1 MB, 2000 rows, columns `name,brand,year,licence,author,sourceUrl,photoUrl`, password re-entry, audit, rows pending under `csv:<label>`. `licence` is an allowed open licence or `permission`, which counts only when the admin ticked the written-permission confirmation and only for `csv:` sources (stored as "Permission").
- The global 64 KB body limit stays; only this exact POST route may carry up to 1.2 MB, and it still checks the admin policy before it reads the body.

### Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F10-l | Formula injection in a cell (`=`, `+`, `-`, `@`, leading spaces, in name or brand) | the row is refused and reported with its line; the rest of the file imports; tested |
| RT-F10-m | NUL, tab and Unicode format characters (right-to-left override) in the file | whole file refused; tested |
| RT-F10-n | Open quote, wrong or duplicate header, extra columns, 2001 rows, over 1 MB, invalid UTF-8, no file, JSON instead of a form | 400 (415 for JSON), nothing staged; tested |
| RT-F10-o | Visitor, ordinary user, wrong or missing password | 401, 403, 403, 403; nothing staged; tested |
| RT-F10-p | `permission` as a licence without the confirmation, from an open source, or next to NC | refused; tested |
| RT-F10-q | Label tricks (`csv:x`, spaces, leading dash, over 28 characters) to impersonate another source | label refused; the source id is always `csv:` plus the checked label; tested |
| RT-F10-r | Re-import of a rejected row or of the same file twice | blocked or duplicate by normalised text; tested |
| RT-F10-s | OBF answer with a foreign or plain-http image host, bad barcode, empty name, junk JSON | those products or photos are dropped; tested with fixtures |
| RT-F10-t | The nightly job asking OBF without anyone listing it | not run; `IsListed` tested |
| RT-F10-u | Import writing to the public catalogue | rows are pending only; tested (no fragrance exists before approval) |

### Blue team
No new package or cookie. One new admin route under the existing admin policy, admin rate limit and no-store filter. The body-size exception is one exact path and method, bounded at 1.2 MB, and the route lowers nothing else. The audit trail holds the label, the permission flag and the counts, never file content or the password. New outbound traffic only from the nightly job to `world.openbeautyfacts.org` over https, and only when listed. `docs/DATA_PRIVACY.md` unchanged: still no personal data (the OBF uploader name is a public contributor name shown as the licence requires; the CSV `author` is what the sender published).

### Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 792 passed (30 new). Web: lint, typecheck, `check:i18n`, `check:contrast`, `build` pass; Playwright `catalog-staging` and `admin` specs pass (import form, wrong password, bad file, formula rows, Turkish, axe).
Not run here: a live call to Open Beauty Facts (none by design, see F10-e).

## Photo storage slice (2026-12-20)
Approving a record now copies its photo once to `Catalog:Photos:Directory` and the public answer links to `GET /api/v1/fragrances/{id}/photo` (anonymous, rate limited, long cache, `nosniff`), never to Wikimedia. Web: the fragrance page shows the picture above the credit line (plain `img` with width, height, alt text; no inline style; CSP unchanged).

| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F10-p1 | Download address on another host, `http`, another port, user info, look-alike host (`upload.wikimedia.org.evil.example`), `file:` | refused before any request; table test |
| RT-F10-p2 | Redirect to another host, redirect loop | refused; at most 3 redirects, only inside `upload.wikimedia.org`; tested |
| RT-F10-p3 | Wrong content type (html, svg, gif, octet-stream), or a body that is not the claimed image (script in svg-like text) | refused; the first bytes must match jpeg, png or webp; tested |
| RT-F10-p4 | Oversized file, with and without a length header | refused at the cap; tested with 2 KB limit and with 9 MB through the admin route |
| RT-F10-p5 | Path traversal or upper-case ids reaching the disk (`../evil`, `a/b`, `UPPER`, empty) | only `[a-z0-9-]` ids touch the disk; the endpoint pattern rejects the rest with 404; tested |
| RT-F10-p6 | Serving a stray file for an id that is not a published fragrance | 404; tested |
| RT-F10-p7 | Download fails (404, network error, bad type) during approve | approve still returns 200, no photo field, endpoint 404, failure logged; tested with five failure cases |
| RT-F10-p8 | Tests reaching the network | none: the downloader client is replaced by an in-memory handler that throws on any other host |

Blue team: one new anonymous route (added to the allow list, rate limited like the other public routes); outbound calls only on admin approve, only to `upload.wikimedia.org`; the production api container keeps its read-only root file system, with one named volume (`catalog_photos`) mounted at `/data/catalog-photos` and owned by the unprivileged user. Backup note: the photos are re-downloadable from the stored source address, but include the volume in the VM snapshot.
Open: no takedown action yet that deletes the stored file (`PhotoStore.Delete` exists for it); the search and list answers do not carry the photo.

## Name cleaning slice (2026-12-20)
`PerfumeNameCleaner` now tidies names from Open Beauty Facts and the admin CSV before dedup and staging (rules in `docs/INTEGRATIONS.md`, "Name cleaning"). It is pure, deletes or re-cases only, never lengthens a name, never touches the brand and keeps EDT/EDP apart.

| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F10-n1 | Name that hides a formula behind a size or word (`100 ml =cmd`, `- +1+1`) | the formula rule checks the original cell and the cleaned name; a row that would start with `=`, `+`, `-` or `@` after cleaning is refused; tested |
| RT-F10-n2 | Name made only of sizes or packaging words (`100 ml`, `Spray`, `()`) | the trimmed original is kept, never an empty name; tested |
| RT-F10-n3 | Very long or repeated tokens to make the output bigger than the input, or a second pass changing the result | output is never longer; idempotence tested; regexes are linear (no nested quantifiers) |
| RT-F10-n4 | Cleaning merging different products (EDT vs EDP, `Parfum Extreme`) | concentration kept; only the first of each kind kept; tested |

Blue team: no new package, route, setting or personal data. Checks: API build 0 warnings, 889 tests pass (new `PerfumeNameCleanerTests`, 70 cases).
