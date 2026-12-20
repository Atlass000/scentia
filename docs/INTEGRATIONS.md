# Integrations

Every external service Scentia talks to, what we send, what we may do with the answer, and
the terms that allow it. **A data source is not used until it is listed here.**
Last updated: 2026-12-20.

## Fragrance data sources

| | Scento | Perfume Picks |
|---|---|---|
| What | Verified perfume database (≈1,400 perfumes; pyramids from houses / authorized retailers) | Fragrance database (≈10,000+), MCP server |
| Endpoint | `https://www.scento.com/api/perfume/v1` (REST, no key) | `https://jdkwlwyysgofljkobpmr.supabase.co/functions/v1/mcp` (MCP over HTTP) |
| Adapter | `apps/api/src/Scentia.Catalog/Infrastructure/Sources/ScentoAdapter.cs` | _not implemented in the new API until permission is granted_ |
| Calls we make | `GET /materials/match?materials=a,b` (≤ 4), `GET /perfumes?q=`, `GET /perfumes/{slug}` | `tools/call search_fragrances {query, limit≤10}`, `get_fragrance {slug_or_name}` |
| Terms (checked 2026-11-25) | ToS §22: may build tools that read from it; may not overload it or "copy it wholesale to rebuild a competing catalogue"; no attribution clause, answers link to scento.com | "Quote freely with attribution: Source: Perfume Picks — Fragrance DNA & Collection Journal (perfumepicks.app)"; commercial use not addressed; 60 calls/minute |
| How we comply | Only on demand for a user's search (≤ 3 source groups per search, ≤ 8 perfumes completed per group, 7-day cache), 1 request per second, hard cap of 30 requests per minute for the whole site, 25-second limit per search, no crawling; every record links to its scento.com page | Same on-demand pattern, ≤ 1 req/1.1 s, attribution on every record; **written permission requested** (see below) |
| Attribution shown | "Data: Scento (scento.com)" + link | "Source: Perfume Picks — Fragrance DNA & Collection Journal (perfumepicks.app)" |
| What we never use | — | MSRP/prices, community scores (until permission covers them) |

How the new API treats everything a source sends (`SourceExtractor`, `ScentoAdapter`): the host comes from configuration, never
from an answer; redirects are not followed; answers over 1 MB are refused; JSON depth is limited; every text is stripped of
control characters and length-capped; links are kept only when `https` and on `scento.com`; source ids must be URL-safe;
a source that is down, slow or sends garbage never breaks a search. Tests: `CatalogUnitTests`, `CatalogApiTests` (a fake
source, no test touches the network).

The old live contract tests were removed with the legacy code (docs/LEGACY.md); a new
live-source check for the C# adapter is planned for M6.

### Not used (and why)

| Source | Reason |
|---|---|
| Fragrantica | No API; terms forbid scraping and AI/retrieval use without written consent |
| Parfumo-derived datasets (Kaggle, TidyTuesday) | Scraped from Parfumo; no licence for our use |
| FragDB, Fragella, Fraganty | Paid beyond tiny free tiers; some derived from Fragrantica |
| ScentRev, ScentVerdict | Terms unclear — permission requested before use |
| Aromatheca (CC BY 4.0) | Project is being rebuilt, no data dump available yet; revisit |

### Permission requests

| Source | Sent | Answer |
|---|---|---|
| Perfume Picks | _pending — Atlas sends_ | |
| ScentVerdict | _pending_ | |
| ScentRev | _pending_ | |

When a source grants bulk use, add an import path (scheduled, rate-limited) and record the
licence text here before enabling it.

## Open data sources (F10)

Chosen by Atlas on 2026-12-20 instead of copying Fragrantica (see `docs/superpowers/specs/2026-12-20-open-data-catalog-growth-design.md`).
Everything an open source gives lands in a **staging table** (`catalog.staging_candidates`); an admin approves each record with the password
before it becomes a catalogue fragrance, and it is created unreviewed (a draft in the v2 tables, no notes). The nightly job
`catalog-source-sync` is off unless `Catalog:SourceSync:Enabled` is true and never publishes.

| | Wikidata | Wikimedia Commons |
|---|---|---|
| What | perfume items: label, brand (manufacturer P176 or brand P1716), year (P571 or P577), image file name (P18) | licence, author and address of the image files Wikidata names |
| Endpoint | `https://query.wikidata.org/sparql` (SPARQL, JSON) | `https://commons.wikimedia.org/w/api.php` (`prop=imageinfo`, `extmetadata`) |
| Adapter | `Scentia.Catalog/Infrastructure/Sources/OpenSources.cs` (`WikidataSource`, `WikidataParser`) | same file (`CommonsClient`, `CommonsParser`) |
| Licence (to verify before the first run) | CC0 for the data | per file; we keep a photo only when the file says CC0, CC BY, CC BY-SA or public domain |
| What we store | name, brand, year, item address, "CC0", "Wikidata contributors"; **no notes** (nothing is invented) | photo address (scaled copy), licence, author, file page address; a photo without author (needed for CC BY and CC BY-SA) or with another licence is dropped, the record stays |
| How we comply | 1 request at a time, 1 second apart (`Catalog:SourceSync:MinIntervalMs`), at most 500 records a night (`MaxPerSource`), items changed since the last run only, no redirects, 8 MB cap, 45-second limit, descriptive agent `ScentiaBot/1.0 (+https://github.com/Atlass000/scentia; open data catalog sync)` (project and public repository only, no personal data) | 20 files per request, same pacing and limits |
| Attribution shown | the fragrance page lists the source ("Data: Wikidata (wikidata.org)", CC0) | "Photo: author, licence" with a link to the Commons file page (API fields `photo.author`, `photo.licence`, `photo.sourceUrl`) |

Allowed licences (`LicenceRules`): CC0, CC BY, CC BY-SA, public domain, ODbL. NC and ND variants and anything unknown are refused.
Allowed licences are listed above; sources with their own rules follow.

### Open Beauty Facts (adapter built, off by default)

| | |
|---|---|
| What | products in the perfume category: barcode, product name, first brand, front image and its uploader |
| Endpoint | `https://world.openbeautyfacts.org/api/v2/search` (`categories_tags_en=perfumes`, `fields=...`, `page_size` at most 1000, `last_modified_t=>cursor`) |
| Adapter | `Scentia.Catalog/Infrastructure/Sources/OpenBeautyFacts.cs` (`OpenBeautyFactsSource`, `ObfParser`); source id `obf` |
| Licence | data ODbL (stored as "ODbL"); images CC BY-SA (stored as "CC BY-SA", author "Open Beauty Facts contributor <uploader>", page `https://world.openbeautyfacts.org/product/<barcode>`). A photo without an uploader, or not on `images.`/`static.openbeautyfacts.org` over https, is dropped; the record stays |
| What we store | name, brand, barcode as source id, product address; no year, **no notes** |
| How we comply | same gate as Wikidata: 1 request per second, one request per run, no redirects, 8 MB and 45-second limits, same agent string (no personal data); share-alike and attribution are met by the credit line next to the photo and the ODbL source line |
| Switch on | not by default. List it: `Catalog:SourceSync:Sources` = `["wikidata","obf"]` (unset means Wikidata only), plus `Catalog:SourceSync:Enabled` = true |
| Before first run | check on the live API that `sort_by=last_modified_t` and `last_modified_t=>` behave as the adapter assumes (the adapter also filters by date itself); until then treat as unverified |

### CSV import by an admin (permitted feeds only)

`POST /api/v1/admin/catalog-staging/import` (multipart form: `file`, `label`, `password`, optional `permission=true`), admin policy and admin rate limit, 1 MB file, 2000 rows, UTF-8.
Web: the form at the top of `/admin/catalog-staging`. Columns, first line required: `name`, `brand`, optional `year`, `licence`, `author`, `sourceUrl`, `photoUrl`.
- **Licence rule:** every row needs a `licence`: an allowed licence from the list below, or the word `permission`. `permission` is accepted only when the admin ticks the confirmation
  "the sender gave me written permission" for that upload, and only for `csv:` sources. It is stored as "Permission". Keep the sender's written permission outside the repository
  (the audit log records label, counts and who confirmed, never the file). Without the tick, `permission` rows are refused. NC, ND and unknown licences are refused as everywhere else.
- **Photos:** `photoUrl` (https) is kept only with `sourceUrl` (the page it came from), the row's licence and, for CC BY and CC BY-SA, an author.
- **Rows land as pending** under source `csv:<label>` (label: 1 to 28 lowercase letters, digits or dashes). A stable source id is derived from brand and name. The same duplicate,
  catalogue and rejection-memory rules as every other source apply. The audit action is `staging.import`.
- **Safety:** the whole file is refused for control characters (tabs and Unicode format characters included), an open quote, a bad header, too many rows or bytes. A row is refused
  (and reported with its line) when any cell starts with `=`, `+`, `-` or `@`, so nothing we store can run as a spreadsheet formula. Password re-entry is required.

### Name cleaning (Open Beauty Facts and CSV import)

`PerfumeNameCleaner` (Catalog Application, pure) runs on the product name from Open Beauty Facts and on the CSV `name` cell, before deduplication and staging. The brand is never touched or merged.
Rules, in order (case-insensitive unless noted; the offline Python tool mirrors exactly these):
1. Size tokens are deleted anywhere: a number (`50`, `3.4`, `3,4`) plus `ml`, `cl`, `l`, `oz` or `fl oz` / `fl. oz.`, with optional space. A bare `l` counts only when no letter follows it (so `No 5 L'Eau` stays); a unit followed by a letter, digit or apostrophe is not a size (`4mlx`).
2. Packaging words are deleted as whole words: `spray`, `vaporisateur`, `vapo`, and `natural` only when next to one of those three (`Natural Instinct` stays).
3. The concentration is kept, because EDT and EDP are different products. `eau de parfum|toilette|cologne` in any case becomes `Eau de Parfum|Toilette|Cologne`; `EDP`, `EDT`, `EDC` become upper case and are not expanded (the output may never be longer than the input). Only the first occurrence of each kind is kept (`Eau de Parfum ... EDP` keeps the first). The word is not moved. A bare `Parfum` is left alone except that `Parfum Parfum` becomes `Parfum`.
4. Letter runs of 4 or more capitals (a word, or a part like `HOMME` in `L'HOMME`) become Title Case, unless the run is a valid Roman numeral (`XIII`). Other casing is kept.
5. Empty `()` and `[]` are deleted, runs of lone `-`, `/`, `,`, `+` separators collapse to the first, whitespace collapses, and `-`, `/`, `,`, `+` and spaces are trimmed from both ends. Repeated until nothing changes.
6. If the result is under 2 characters or longer than the input, the trimmed original is kept.
The cleaner only deletes, re-cases or collapses; it adds no characters except the fixed `Eau de ...` spelling. The CSV formula rule runs on the original cell and again on the cleaned name, so cleaning cannot hide or create a leading `=`, `+`, `-` or `@`. The stable CSV id is derived from the cleaned name, so `Yara Eau de Parfum` and `100 ml Yara EAU DE PARFUM Spray` are one record.

Brand or shop feeds and prices stay under F7 (permitted feeds only).
Open items: the Wikidata class id for perfumes (`Catalog:SourceSync:PerfumeClass`, default `Q131746`) must be checked on wikidata.org before the first run;
photos are no longer hot-linked: when an admin approves a record, the API downloads the photo once (`PhotoDownloader`) and serves it from `GET /api/v1/fragrances/{id}/photo`.
Photo download rules: https on `upload.wikimedia.org` only (port 443, no user info), redirects only inside that host (at most 3), jpeg, png or webp whose first bytes match the type, 8 MB cap (`Catalog:Photos:MaxBytes`), 30-second limit, the same descriptive agent as the sync, no personal data. Files live in `Catalog:Photos:Directory` (production: the `catalog_photos` volume at `/data/catalog-photos`); the endpoint sends `Cache-Control: public, max-age=31536000, immutable` and `X-Content-Type-Options: nosniff`. If the download fails, the approval still succeeds, the failure is logged and the page keeps the drawn scene; the API only shows `photo` once the stored file exists, and its `url` is always our own endpoint.

## Price sources (F7)

No price source is active yet. A shop is added by an admin (`/admin/sellers`); until a shop gives written permission for a feed, prices are
typed by hand and each row says `admin`. **A feed is not switched on until the shop and the permission are listed here.**

| Shop | Source type | Address read | Permission | May we keep and show its past prices for 180 days? | Listed on |
|---|---|---|---|---|---|
| _none yet_ | | | | | |

The fifth column is the shop's written answer to "may we keep and show the prices you gave us for 180 days". History is switched on for a shop (`/admin/sellers`, password) only after a yes is listed here and its place is saved in the shop's note; a shop without a yes has no price points stored.

How a feed is read (`FeedFetcher`, `FeedImporter`): https only and on the shop's own site; redirects are not followed; the answer is capped at
1 MB and 5,000 rows; only the fields `variantId` or `gtin` (or `brand` and `name`), `price`, `sizeMl`, `url`, `inStock` are used and nothing else is stored; a row with no id or GTIN is linked only when its normalised brand, name and concentration equal exactly one of our variants and a size is given, otherwise close names wait in the admin review queue and are never linked by guess; prices outside
50 to 100,000 TRY, links off the shop's site and unmatched rows are skipped and counted; a price that jumps by more than 60 percent is held; a
failed run keeps the old prices ageing. No scraping of any site.

## Other services

| Service | Data sent | Purpose |
|---|---|---|
| Firebase (Auth, Firestore, Functions, Hosting) | all app data | backend |
| Stripe | email, payment details (Stripe-hosted) | subscriptions |
| Expo push | push token | notifications |
| Store search links (Amazon, Notino, FragranceNet) | fragrance name in the URL, opened by the user | where to buy (affiliate) |

Anthropic (Claude API) is **no longer used** (removed in phase 2; search is our own ranking).

## Fonts and images (redesign)
| Asset | Source | Licence | Where |
|---|---|---|---|
| Bodoni Moda 400 (upright and italic, Latin and Latin Extended) | copied from the npm package `@fontsource/bodoni-moda` into `apps/web/app/fonts/` (self-hosted, no run-time call to a font service) | SIL Open Font License 1.1 (`apps/web/app/fonts/OFL.txt`) | headings and wordmark, `apps/web/app/layout.tsx` (`next/font/local`, small Latin faces preloaded) |
| Flower pictures, 27 flowers x 4 stages (bud to bloom), `apps/web/public/flowers/` (800 px) | supplied by the owner (Atlas) as `Scentia-27-1000px.zip` on 2026-12-19. Per its README they are AI-generated illustrations made for this project, not photographs or a CC0 archive; no third-party photos; no exclusive-rights or copyright guarantee; not for botanical identification. Most were upscaled from about 313 px sources | owner to confirm the tool's terms allow commercial use before launch | fragrance page scene (`components/scene/FlowerPhoto.tsx`); the page labels them as an illustration |

Photographs and motion clips (redesign step 2 onwards) are listed here with author, source link and licence before they are used.
