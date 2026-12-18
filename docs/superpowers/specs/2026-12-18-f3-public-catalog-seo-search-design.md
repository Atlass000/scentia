# F3: Public catalog, SEO and search (design)

Status: approved by owner 2026-12-18 (answers: drafts searchable but kept out of the sitemap; 24 per page and 200 pages deep; Lighthouse becomes a required check after a stable week).
Phase: F3 of the 2027 roadmap. Builds on F2 (v2 model, `Catalog:ModelV2`) and ADR-028 (the catalog is public; a quota applies only to the personal finder).

## Goal

Anyone, signed in or not, can browse and search the catalog we already hold, and search engines can index it, without using up the finder quota.
Nothing is fetched from outside sources for a browse or catalog search: these pages read our own database only (Scento ToS §22 stays respected).

## What exists today

`/{lang}/fragrance/{id}` (detail, with `generateMetadata`), `/sitemap.xml` (finder and detail pages, hreflang alternates), `robots.txt`, API `GET /api/v1/fragrances/{id}`, `/ids`, `/{id}/similar`. The finder is the only way to find a perfume, and it counts against the quota.

## Scope

1. **Catalog API (public, rate limited, cacheable)**
   - `GET /api/v1/catalog/search?q=&brand=&family=&gender=&note=&page=`: text search over name and brand, plus filters, paged (24 per page, max page 200). No source call, no quota, no history entry.
   - `GET /api/v1/catalog/brands` and `GET /api/v1/catalog/brands/{slug}`: brand list and a brand's fragrances.
   - Change from the first draft: search matches a normalised `search_key` column (brand and name, same `TextNormalizer` as the finder) instead of the `unaccent` and `pg_trgm` extensions, because the production database role cannot create extensions (`infra/prod/db-roles.sql`). A trigram index can be added later by a database owner if the catalogue grows. Results hide `hidden` records; drafts are included (owner decision in F2), each with its source attribution.
   - `Cache-Control: public, max-age=300`, and the same ID and query validation rules as today (length caps, allowed characters, no raw SQL).
2. **Public pages (Next.js, server-rendered, en and tr)**
   - `/{lang}/catalog` (search and filters), `/{lang}/brands`, `/{lang}/brands/{slug}`.
   - The detail page gains structured data (`schema.org/Product` without price or rating, since neither exists yet), canonical URL, `hreflang`, and a link back to the brand.
   - Pages are rendered on the server with revalidation (ISR, 5 minutes). Query-string pages are `noindex`, brand and detail pages are indexable.
3. **SEO plumbing**
   - Sitemap becomes an index with paged sitemaps (limit 5 000 URLs each) and includes brand pages. `lastmod` from `UpdatedAt`.
   - `robots.txt` keeps blocking `/api/`, `/account`, `/admin`.
   - Open Graph and Twitter tags on catalog pages. No fabricated images: pages without a source image show none.
4. **Performance gate in CI**
   - Lighthouse CI on `/en/catalog`, a brand page and a detail page against the mock API used by e2e. Budgets: performance 90 or more, accessibility 100, SEO 100, LCP under 2.5 s on the CI profile. The job fails on a regression.

## Not in F3
Prices, ratings, reviews (F5 to F7); natural-language search (F8); account features. The personal finder keeps its quota exactly as today.

## Security and privacy
- No new personal data; `DATA_PRIVACY.md` unchanged. Catalog search does not log the query text with an identifier, only the standard request log line (no query string).
- Abuse: the public read policy rate limit applies per address; page size and page depth are capped so a crawler cannot walk the whole table in one request; `q` is capped at 100 characters. Expensive trigram queries get a statement timeout of 2 s.
- Red/Blue gate report `docs/security-gates/F3-public-catalog.md`: injection in `q` and filters, enumeration and scraping rate, cache poisoning through query parameters, draft or hidden leak, and open-redirect checks on brand slugs.
- ADR-028's change of behaviour (anonymous finder cap) is already how it works; F3 only makes sure browse and catalog search never touch the quota. The cap value itself is not changed here.

## Slices
1. API: extensions and indexes migration, catalog search and brand endpoints, tests (allowed, denied, injection, paging caps).
2. Web: catalog and brand pages (en and tr strings, `check:i18n`), detail page metadata and structured data.
3. Sitemap index, robots, Open Graph.
4. Lighthouse CI job and budgets; e2e for the new pages (axe included).
5. Gate report and PR.

## Questions for the owner
1. Should drafts (fetched on demand, not yet reviewed) appear in the public catalog and sitemap, or only published records? Recommendation: drafts are searchable but kept out of the sitemap until reviewed, so search engines only index reviewed pages.
2. Is a catalog search page limit of 24 results per page, 200 pages deep (4 800 results per query) fine for now?
3. May I add Lighthouse CI (free, runs in GitHub Actions) as a required check after it has been stable for a week?

## F3 gate
Catalog pages reachable without sign-in and without touching the quota (tested); Lighthouse budgets met in CI; sitemap valid; Red/Blue report with no open Critical or High; owner approval.
