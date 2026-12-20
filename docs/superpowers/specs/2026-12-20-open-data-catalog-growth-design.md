# Growing the catalog from open data, with a daily update agent

Status: approved by Atlas on 2026-12-20 with the recommended answers (Wikidata + Commons first, admin approval for every batch, attribution on the page). Build in slices.

## Decision that led here

Atlas asked (2026-12-20) to copy all perfumes and photos from Fragrantica. We do not do that: its terms and the photo
copyright do not allow copying, and `AGENTS.md` rule 4 forbids scraping sites whose terms forbid it. Atlas chose
"open data + import tool" instead.

## Sources (licences must be re-checked before the first import)

| Source | What it could give | Licence (to verify) | Photos |
|---|---|---|---|
| Wikidata | perfume items: name, brand, year, perfumer, notes where present | CC0 | links to Wikimedia Commons files |
| Wikimedia Commons | bottle photos | per-file (CC BY, CC BY-SA, public domain) | only files with a reusable licence, with author and licence stored |
| Open Beauty Facts | perfume products, brand, barcode | ODbL (data), CC BY-SA (images) | allowed with attribution and share-alike |
| Brand or shop feeds | notes, photos, prices | by written permission only | per permission |
| Admin file import | CSV that Atlas or a shop sends with permission | per sender | per sender |

Expected result: open sources hold names and brands for many perfumes, but note lists and photos are patchy. The catalog
will grow in width (names, brands, years) faster than in depth (notes). Fragrances without reviewed notes already show
"not reviewed yet" in the catalog.

## Design

1. **Import port** `ICatalogSource` in the Catalog module: returns candidate records with `source`, `sourceId`, `licence`,
   `author` and `retrievedAt` per field (provenance exists since F2).
2. **Staging, not publishing.** Candidates land in a staging table. Rules before anything goes public: licence allowed,
   name and brand present, no duplicate (match by source id, then by normalised name and brand), no invented notes.
3. **Admin review queue** (same pattern as the F7 fuzzy match queue): new batches are approved by an admin with password
   re-entry; trusted-source auto-publish stays off at first.
4. **Photos:** stored only with licence, author and source URL; shown with attribution on the fragrance page; files are
   downloaded once and served from our own storage, not hot-linked. No photo means the existing drawn scene.
5. **Daily agent** (`Catalog:SourceSync:Enabled`, default false): a nightly job per source asks for records changed since the
   last run, respects rate limits and each source's terms, writes to staging, and posts a count to the admin page. It never
   publishes alone in the first release.
6. **Deletion and takedown:** one admin action removes a record or photo and blocks re-import (rejection memory).

## Open questions for Atlas

1. Start with Wikidata + Commons only, then add Open Beauty Facts? (recommended)
2. Keep admin approval for every batch at first? (recommended; auto-publish later per source)
3. Is attribution on the fragrance page ("Photo: author, licence") acceptable? (required by most licences)

## Out of scope

Fragrantica, Parfumo, Basenotes and any site whose terms forbid copying; paid APIs (need Atlas's approval).
