# F7: Sellers, stores and prices, Turkey first (design)

Status: approved by the owner on 2026-12-19 (recommended settings for all six questions in section 9). Built in one pull request.
As built, differences from the text below: sellers, feeds and offers live in the Catalog module (schema `catalog`) instead of a new module, because offers already sit there and no second DbContext was needed; seller status is `active` or `paused` (no `pending`); the feed reader matches by variant id or GTIN only (no name matching); feed pages in the admin panel are not built yet (the API for feeds exists); the review queue is the feed run log (held and unmatched counts).
Phase: F7 of the 2027 roadmap. Builds on F2 (the empty `sellers`-ready `offers` table) and F3 (public pages). Rules: `AGENTS.md` rules 3, 4, 6 and 7. CLAUDE.md: "Only permitted feeds; stale prices are never shown as current."

## Goal
Let a visitor see where a fragrance can be bought in Turkey, at what price, and how fresh that price is, without Scentia selling anything itself and without taking a price from a place that did not allow it.

## Scope

### 1. What we show
Per fragrance variant (size and concentration, from F2): a list of offers. Each offer has the seller name, price in TRY, a link to the seller's own page, the time the price was last confirmed, and a label saying how we got it (feed from the seller, affiliate feed, or entered by an admin). No stock promises: "in stock" only if the feed says so, and then with the same check time.

### 2. Where prices may come from (the hard part)
Nothing is scraped (AGENTS.md rule 4). A seller is added only when one of these is true and recorded in `docs/INTEGRATIONS.md` before use:
1. **Seller feed**: the seller gives us a product feed (CSV, XML or JSON URL) and says in writing that we may show it.
2. **Affiliate network feed**: a network the owner has an account with exposes the merchant's feed under its programme terms.
3. **Admin entry**: for a pilot, an admin types a price and a source note by hand (slow, but legal and honest).
Which Turkish retailers and networks allow this is **not verified**: it needs the owner's outreach and a lawyer's look at each agreement. The design works with zero, one or many sources; with none, the offers section simply does not appear.

### 3. Freshness rules (never show stale as current)
- Every offer stores `checked_at`. The page always prints "Price checked <relative time>".
- Under 24 hours: shown normally. 24 to 72 hours: shown with a "may have changed" note. Over 72 hours: the price is hidden and the row says "price not confirmed", the link stays.
- A feed run that fails keeps the old rows (their age keeps counting), never refreshes `checked_at`, and logs the failure. A fragrance missing from a successful feed run loses its offer at once.
- Prices from another currency are not converted; v1 is TRY only.

### 4. Sellers
New table `catalog.sellers`: id, name, slug, site url (https only), country, source type, status (pending, active, paused), contact note, created at. Only admins create or pause a seller. Each seller shows a plain "About this seller" box (name, site, how its prices reach us). No seller accounts, no self-service dashboard in v1.

### 5. Money and disclosure
- Scentia takes no payment and ships nothing: every offer is an outbound link. No checkout in Scentia.
- If an affiliate link earns Scentia money, the page says so in one plain sentence next to the list, and the "How prices work" page explains it. Sorting never depends on commission: the default order is lowest confirmed price first, then freshness. A paid placement is not part of v1.
- The outbound link uses `rel="noopener noreferrer sponsored"` where it earns money, goes through no tracking redirect of our own, and carries no user id. (Click counting, if wanted, is a separate owner decision with a privacy line.)
- Turkish rules on advertising, price display and affiliate disclosure need a lawyer's review before launch (finding F7-a below).

### 6. Safety against bad data
- Sanity checks on every feed row: price a positive number, under a per-fragrance ceiling and above a floor (a 10-lira price for a 100 ml niche perfume is rejected and logged), https links on the seller's own domain only, text stripped and length-capped, same limits as `SourceExtractor` (1 MB answer, no redirects, host from configuration).
- Matching a feed row to a variant uses barcode (GTIN) when present, otherwise exact brand + name + size after normalisation; ambiguous rows go to an admin review list and are not shown.
- Counterfeit risk: sellers are admitted by an admin, can be paused at once, and the page says Scentia does not verify authenticity.
- A suspicious jump (more than 60 percent in one run) holds the row for review.

### 7. Architecture
- New module `Scentia.Sellers` (schema `sellers`) with its own DbContext: sellers, feed definitions, feed runs (log only), a review queue. It writes into the F2 `offers` table through a Contracts port `IOfferWriter` implemented by Catalog, so modules still reference only `Scentia.Contracts`.
- Read side: Catalog serves offers for a variant; `GET /api/v1/fragrances/{id}/offers` is public, cached 5 minutes, rate limited with `public`, in the architecture allow list. Admin endpoints under `/api/v1/admin/sellers` (admin policy, password for pausing).
- A scheduled `FeedRunner` (hosted service, same pattern as the retention worker) fetches each active feed at most once an hour, with the same outbound limits as the Scento adapter. No personal data is involved, so `docs/DATA_PRIVACY.md` only gets a "no personal data" note.

### 8. Web
Offers box on the fragrance page (seller, price, "checked 3 hours ago", link), a "How prices work" page, an "About this seller" page, an admin page for sellers, feed runs and the review queue. English and Turkish, axe clean, no colour-only meaning, prices formatted with the visitor's locale and TRY.

## Security (Red/Blue gate: `docs/security-gates/F7-sellers.md`)
Malicious or broken feeds (huge files, redirects to other hosts, script in names, absurd prices), feed host takeover (host from configuration, https only, no redirect), price manipulation by a seller to rank first (sanity checks, jump hold, the order rule), link abuse (domain allow list per seller, `noopener`), stale price shown as current (age rules tested with a fake clock), admin misuse (password re-entry for pausing, every action in the audit log), data leaking through the offers endpoint (nothing personal exists there).

## Out of scope
Selling or checkout on Scentia, seller self-service accounts, paid placement, price alerts and history charts (a later phase, they need accounts and e-mail consent), other countries and currencies, user-submitted prices.

## 9. Questions for the owner
1. **Sources first**: start with admin-entered prices for a few trusted shops while you talk to sellers and networks (recommended), or wait until the first real feed exists?
2. **Affiliate money**: allowed in v1 with the plain disclosure sentence (recommended), or no affiliate links at all for now?
3. **Staleness**: show prices up to 24 hours as normal, up to 72 hours with a warning, hide after that (recommended), or stricter (24 hours only)?
4. **Default order**: lowest confirmed price first (recommended) or alphabetical by seller to avoid any price-race pressure?
5. **Click counting**: none in v1 (recommended, no privacy cost), or count outbound clicks per seller without any user id?
6. **Lawyer**: may I add "legal review of price display, advertising and affiliate rules" as a launch blocker next to the F5 user-content review (recommended)?

## Plan (after approval, one pull request from `main`, commits per slice)
1. `Scentia.Sellers` module, sellers table, `IOfferWriter`, admin entry of offers, freshness rules with tests. 2. Public offers endpoint and web box, "How prices work" page. 3. Feed runner with the safety checks and fake feeds in tests. 4. Admin pages for feeds and review queue. 5. Gate report and `INTEGRATIONS.md` / `DATA_PRIVACY.md` notes.
