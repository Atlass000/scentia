# F3 gate report: public catalog, SEO and search

Date: 2026-12-18. Scope: `apps/api` (Scentia.Catalog browse endpoints), `apps/web` (catalog, brands, sitemap, structured data), CI (Lighthouse).
Design: `docs/superpowers/specs/2026-12-18-f3-public-catalog-seo-search-design.md`.

## What was built
`GET /api/v1/catalog/search`, `/catalog/brands`, `/catalog/brands/{slug}`, `/catalog/sitemap` (anonymous, rate limited, cacheable 5 minutes; no outside source, no quota, no history).
Web pages `/{en,tr}/catalog`, `/brands`, `/brands/{slug}` (server rendered, plain GET form and plain links, so they work without JavaScript), header link, sitemap with catalog, brands and reviewed fragrances (drafts excluded),
JSON-LD `Product` (no price or rating) and Open Graph on fragrance pages, Lighthouse CI job (`lighthouse.yml`, not yet a required check: it becomes required after a week of stable runs, as the owner decided).

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F3-a | SQL or LIKE wildcards in `q` (`%`, `_`) | Text is normalised (punctuation removed) and the LIKE pattern is escaped; tested that `%` and `_` never widen a result |
| RT-F3-b | Oversized or malformed input: `q` over 100 characters, bad brand, note or gender, page 0 or 201 | 400 with a problem answer, tested |
| RT-F3-c | Walking the whole table | Page size fixed at 24, depth capped at 200 pages (4 800 rows per query), public rate limit per address |
| RT-F3-d | Hidden or unreviewed records leaking | Hidden never returned; drafts are returned marked "not reviewed" (owner decision) but never put in the sitemap; tested |
| RT-F3-e | Script injection through names (stored text from a source) in lists, brand pages and JSON-LD | React escapes text; JSON-LD escapes `<`; e2e with the hostile fixture: nothing runs, no extra script or image |
| RT-F3-f | Search results indexed as duplicate content | Any page with a query string is `noindex,follow`; canonical URLs set; the sitemap lists only bare pages |
| RT-F3-g | Quota bypass or exhaustion through catalog calls | The browse endpoints never call `ISearchGate`; the finder quota is unchanged |
| RT-F3-h | Admin pages crawled | `/admin` added to `robots.txt` disallow (pages were already noindex) |

## Blue team
Same security headers and nonce CSP as before (CSP e2e passes with the JSON-LD block, which is data and not executable). No new personal data; `DATA_PRIVACY.md` unchanged. Request logs carry no query string.

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 401 passed. Web: lint, `tsc --noEmit`, `check:i18n` (386 keys), `check:contrast`, `build`, full Playwright suite (116 tests) pass. Lighthouse (3 runs each, mock API):
performance at least 0.9, accessibility 1, SEO 1, LCP under 2.5 s on `/en/catalog`, a brand page and a fragrance page. Fixing it needed larger tap targets in the header, footer and result lists.

## Open
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F3-a | The sitemap is one file capped at 5 000 fragrances; a paged sitemap index is needed once the catalog is larger | Low | when the catalog nears the cap |
| F3-b | No trigram index: the LIKE search scans `search_key`; fine for thousands of rows | Low | add `pg_trgm` through the database owner if the catalog grows; the production role cannot create extensions |
| F3-c | The catalog is empty until an admin runs the v1 to v2 migration (`POST /api/v1/admin/catalog/migrate-v2`) | Info | run it during the pilot setup (documented in the runbook of F2) |
| F3-d | Lighthouse runs on the mock API in CI, not on production data | Low | repeat on the pilot site in F9 |

No Critical or High findings.
