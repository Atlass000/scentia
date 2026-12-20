# F7 gate report: sellers, stores and prices (Turkey first)

Date: 2026-12-19. Scope: `apps/api` (`Scentia.Catalog` offers, feeds and rules, `Scentia.Admin` shop endpoints, `Scentia.Contracts`), `apps/web` (fragrance page offers box, `/{lang}/prices`, `/admin/sellers`).
Design: `docs/superpowers/specs/2026-12-19-f7-sellers-prices-design.md` (approved: recommended settings). Built as one pull request in four commits (shops and rules, public API and web, feeds, docs).

## What was built
- Shops (`catalog.sellers`) and offers (`catalog.offers`, extended): created and paused by admins only. Admin entry of prices now; a hand-typed price needs a variant, an active shop, a price from 50 to 100,000 TRY and a link that is https and on the shop's own site.
- Freshness rules (`OfferRules.Freshness`): under 24 hours normal, 24 to 72 hours "may have changed", over 72 hours the price is hidden and only the link stays. Every offer prints its check time.
- Public `GET /api/v1/fragrances/{id}/offers`: only active shops, only published fragrances, cached 5 minutes, `public` rate limit. Order: confirmed prices first, lowest first, then freshest; commission never matters.
- Feeds (`FeedFetcher`, `FeedImporter`, `FeedRunner`): hourly, only for enabled feeds of active shops, no feed exists until an admin sets one with the password. Per-row checks, 60 percent jump hold, removal of offers a good run no longer lists, counts-only run log. A failed run changes nothing and never refreshes a check time.
- Web: "Where to buy" box (hidden when there are no offers), "How prices work" page, admin page for shops, prices and pausing (password). English and Turkish, axe clean.
- No personal data: `docs/DATA_PRIVACY.md` and `docs/INTEGRATIONS.md` updated. No price source is active; the table of permitted shops is empty on purpose.

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F7-a | A stale price shown as current | prices over 72 hours are `null` in the API; 24 to 72 hours carry `stale`; tested with rows aged 80 and 30 hours |
| RT-F7-b | A link that leaves the shop's site (other host, look-alike host, `http`, user info, `javascript:`, protocol-relative) | all refused for hand entry, feed rows and feed addresses; table test with 11 cases |
| RT-F7-c | Absurd or hostile prices (10 TRY, 9,999,999 TRY, negative, text) | refused; feed rows counted as rejected; a text price in a feed parses to nothing, never to a guess |
| RT-F7-d | A shop pushing its price up or down to game the order | more than 60 percent in one run is held and the old price keeps ageing; the order uses confirmed price only |
| RT-F7-e | Feed host takeover and redirects | the address must be on the shop's own site over https; a redirect answer is an error; no cross-host following; tested |
| RT-F7-f | Huge or broken feed | answers over 1 MB, malformed JSON and a wrong shape are errors; rows past 5,000 are ignored; 500 answers keep the old data; tested |
| RT-F7-g | A failing feed refreshing prices | check time stays old and the feed is marked failed; tested with the real runner and a fake server |
| RT-F7-h | Ordinary user or visitor on shop and price admin routes | 401 and 403; the existing admin architecture test walks every admin route, including the new ones |
| RT-F7-i | Pausing or feed changes by a hijacked admin session | pausing a shop and setting a feed need the password again (wrong password 403); every change is in the audit log |
| RT-F7-j | Probing the public endpoint with odd ids | markup and unknown ids answer 404; unpublished fragrances show nothing |
| RT-F7-k | Script or markup in shop names | refused (400); the web renders names as text |

## Blue team
No new package, cookie or header. One new anonymous endpoint, in the architecture allow list. The only new outbound call is the feed reader, off until an admin sets a feed, https only, no redirects, 1 MB cap, 15-second limit, shop's own host only. Feed content is parsed into five fields and never stored raw. Outbound links carry `rel="noopener noreferrer"` and `sponsored` when a link earns money, and no tracking redirect or user id.

## Open findings
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F7-a | Legal review of price display, advertising and affiliate disclosure for Turkey is not done; which shops and networks allow feeds is not verified | High for launch | launch blocker next to F5-h; owner outreach and a lawyer |
| F7-b | No price is shown until an admin types one or a permitted feed exists | Info | expected; nothing is invented (AGENTS.md rule 3) |
| F7-c | Fixed 2026-12-19: the shops page shows each shop's feed, its last run counts, and sets the feed (password re-entry, https on the shop's own site) | Closed | e2e covers wrong and right password |
| F7-d | Feed rows match by variant id or GTIN only; most feeds will have GTINs only if the catalogue has them | Low | design written: exact normalised brand, name, size and concentration may link, fuzzy matches need an admin click (`docs/superpowers/specs/2026-12-20-f7-price-history-and-matching-design.md`, part 2, waiting for owner approval) |
| F7-e | One price per shop, variant and size; no price history or alerts | Info | design written: append-only price points, 30 and 90 day lowest and highest with an enough-data rule, no discount claims, behind a switch that stays off until the lawyer review (same spec, part 1, waiting for owner approval); alerts stay out of scope |

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 555 passed with F6 merged in (rules, public and admin API, feed parser, fetcher, importer, runner, architecture).
Web: lint, `tsc --noEmit`, `check:i18n` (641 keys), `check:contrast`, `build`, full Playwright suite (134 tests with the F6 pages and the new offers tests, axe and CSP checks) pass.
Not run here: Lighthouse budgets (run in CI) and a feed against a real shop (none is permitted yet).
