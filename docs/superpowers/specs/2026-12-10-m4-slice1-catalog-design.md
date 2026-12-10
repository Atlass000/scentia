# M4 slice 1 design: catalog, finder and fragrance pages

Status: **proposal, waiting for the owner's approval**. Builds on `PRD.md` (F-03, F-04, F-05, F-12),
`DATA_MODEL_POSTGRES.md` (`catalog` schema), `INTEGRATIONS.md` and the legacy implementation in
`backend/functions/src/catalog` (ported, not copied blindly).

## Goal

A visitor, signed in or not, picks notes and a preference and gets a ranked list of **real** perfumes; every perfume has a
public page with its note pyramid, accords and clear source attribution. No invented text, ratings, reviews or prices.

## Scope

In: Catalog module (API + database), data sources (Scento now, Perfume Picks once permitted), search and ranking, finder page,
fragrance page, notes vocabulary (EN/TR), sitemap and basic SEO. Out (later slices): favorites, history, plan limits, payments,
referrals, admin editing.

## Backend

- New project `Scentia.Catalog` with the same layering as Identity (Domain, Application, Infrastructure, Api; ADR-020), own
  PostgreSQL schema `catalog`, own `DbContext` and migrations. It must not reference Identity; the architecture tests are extended
  to cover it (layers, anonymous allow-list, no dependency between modules).
- Tables as in `DATA_MODEL_POSTGRES.md`: `houses`, `fragrances`, `notes` (seeded from the existing `notes.json`: 8 families, EN and TR names),
  `fragrance_notes` (tier, position), `accords`, `perfumers`, `fragrance_sources` (source, url, attribution, licence, fetched_at),
  `unmapped_notes`, `source_cache`. Ids stay `house-slug--name-slug`.
- Endpoints (all anonymous, rate limited, JSON, `Cache-Control` public for catalog data):
  - `GET /api/v1/notes` : the vocabulary, with names for the requested language.
  - `GET /api/v1/fragrances/search?notes=a,b,c&preference=both|niche|designer` : up to 10 ranked results with score, matched notes, house, year.
  - `GET /api/v1/fragrances/{id}` : full record with sources and attribution.
- Ranking: the explainable overlap score from phase 2 (exact note = 3, same family = 1, normalised to 0..1, ties by popularity then name),
  now in SQL plus a small C# scorer. The smarter engine stays in M4+ ("phase 3" in the old roadmap).

### Data sources and how we stay inside their terms

| Source | Use | Conditions |
|---|---|---|
| Scento (free API) | on demand when our catalog is thin for a search | at most ~1 request/s, at most 6 source calls per search, 7-day cache of answers, links back to scento.com; **never crawl or bulk-copy** |
| Perfume Picks | same pattern | **disabled until Atlas has written permission** (still pending in `INTEGRATIONS.md`); one switch in configuration |

- Search first uses our own catalog; sources are asked only when fewer than 6 results exist (as in the old version). The catalog therefore
  grows only from what visitors really search for.
- Source answers are untrusted input: JSON only, size cap (1 MB), timeout (10 s), no redirects to other hosts, fixed hosts from
  configuration (no URL ever comes from a visitor, so no SSRF), every text field length-capped and stored as plain text, every URL
  accepted only if `https` and on the source's own domain, notes mapped to our vocabulary (unknown names kept out of sight).
- Abuse and cost protection: per-IP rate limit on search, a **global budget of source calls per minute**, negative results cached too,
  and if a source is down, search still answers from the catalog.

## Web

- `/finder`: note picker (searchable list grouped by family, up to 4 notes, keyboard friendly, chips for the chosen notes), preference
  selector, results list with score and matched notes, empty and error states, fully translated (EN/TR) and accessible.
- `/fragrance/[id]`: public, server-rendered page: name, house, year, pyramid, accords, source attribution with link; `generateMetadata`
  for title/description, JSON-LD `Product`-less `Thing` markup without ratings; `noindex` for unknown ids (404).
- Language prefix in URLs (`/en/...`, `/tr/...`) with `hreflang` and a sitemap, so that fragrance pages are indexable in every language.
  This is the route change planned for M4; the cookie stays as the way to remember the choice.

## Security and privacy

- All inputs validated (note ids from the vocabulary only, max 4, preference enum); parameterised queries only.
- Public endpoints return only catalog data; no user data is involved in this slice. Search queries are **not stored** here (history comes with slice 2 and its own privacy entry).
- Red/Blue gate at the end: SSRF and redirect abuse, oversized/malicious source answers (fake sources in tests), injection through source text, quota/cost abuse, enumeration is not a concern (public data).

## Tests

Unit: ranking, merge, normalisation (ported from the legacy tests). Integration: API against PostgreSQL with a **fake source server** (no network in CI).
Contract tests against the real services stay in a separate, manually/weekly run. Browser: finder and fragrance page with axe and the CSP checks.

## Done when

1. Search and fragrance pages work end to end with real source data (shown to the owner with screenshots).
2. Tests above pass in CI; ASVS rows for V1/V2/V4/V5 updated with proof; M4-slice-1 gate report written.
3. Attribution is visible on every record; nothing generated is presented as source data.

## Questions for the owner

1. **Perfume Picks:** send the permission request (text in `INTEGRATIONS.md`) and tell me the answer; until then only Scento is used. OK?
2. **Scento:** their terms forbid copying the catalog "wholesale". Our on-demand approach is compliant, but I recommend also e-mailing them once to say what we do. OK?
3. **Empty start:** the catalog starts empty and fills as people search, so the first searches are slower. Alternatives: (a) accept this, (b) a small, rate-limited, one-off warm-up of popular perfumes (needs source permission first). Recommended: (a).
4. **URLs with language prefix** (`/en/finder`, `/tr/finder`) now, as described. OK?
