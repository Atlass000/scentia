# Security gate report: M4 slice 1 (catalog, finder, fragrance pages)

Date: 2026-12-10. Scope: new module `Scentia.Catalog` (vocabulary, ranking, Scento adapter, three public endpoints plus an id list for
the sitemap), the finder and fragrance pages, language-prefixed addresses, sitemap and robots. Method: `SECURITY_GATE.md`.
All attacks run against our own code with a fake source; nothing here touched a real third-party service.

Honest limit: written and run by the same team that built it; an independent test is planned for M7.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-C0 | High (availability) | 20 identical searches at the same moment made the catalog writes deadlock in PostgreSQL and 2 to 4 of them failed with HTTP 500 (found by `CatalogRedTeamTests.Parallel_identical_searches_*`) | **Fixed.** Catalog writes take one advisory lock, the cache write is a single upsert, and a failed write can no longer fail a search (it only logs). Repeated 6 times, always green. |
| RT-C-test | Medium (process) | The first draft of the test fixtures let a rate-limit test reach the real source on the internet | **Fixed.** Sources are switched off unless a fixture installs a fake one; the network proxy log of the final run shows no outside connection. |

No Critical, High or Medium findings remain open.

## Attacks tried and held

- Hostile source data (`<script>`, `<img onerror>`, `javascript:` link, path-like ids, huge texts, wrong types, deeply nested JSON):
  capped, stripped or dropped; shown as plain text in search results and on the page; nothing runs (`CatalogUnitTests`, `CatalogApiTests`, `catalog.spec.ts` RT-C1, RT-C2).
- Source answers: 500 errors, network failure, HTML instead of JSON, 2 MB answer, redirect to another host: search still answers, redirect never followed.
- Abuse: more than 4 notes, unknown notes, bad preference or language, SQL injection strings, path traversal and upper-case ids: 400 or 404, the source is never called.
- Load: per-IP rate limits (searches 20/min, reads 120/min), global source budget (30/min, tested with a budget of 2), 20 parallel searches.
- Public caching safety: catalog answers never carry `Set-Cookie`, `Server` or stack traces.
- Web: forged `x-locale` header ignored, address language wins over cookie, upper-case or unknown language prefix is a 404, old language-less addresses redirect.
- Architecture: Domain and Application know nothing of the database or HTTP clients; Catalog and Identity do not reference each other; every anonymous `/api` endpoint must be on the allow-list and rate limited.

Also verified: no WCAG A/AA violations found by axe on all pages (now including finder and fragrance pages, hostile one included) in English and Turkish;
`npm audit` and NuGet audit clean; 125 API tests and 51 browser tests pass.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| Catalog starts empty and fills only as people search; the first search for a new combination can take several seconds (source pacing) | Info | slice 5 (admin) / bulk import if a source permits |
| Perfume Picks is not connected until Atlas sends the permission request and relays the answer | Info | when answered |
| Source text is shown as the source gave it (English descriptions even on Turkish pages; unmapped note names untranslated) | Info | M5 content review |
| The finder runs only in the browser (no saved searches yet) | Info | slice 2 |
| `style-src 'unsafe-inline'` still present | Info | M4 last slice |

## Result

Gate passed for M4 slice 1.
