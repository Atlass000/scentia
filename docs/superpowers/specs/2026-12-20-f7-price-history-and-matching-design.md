# F7 follow-up: price history and matching beyond GTIN (design)

Status: approved by the owner on 2026-12-20 with the recommended answers (section 8). Built behind the setting `Prices:HistoryEnabled` (default false); history is not shown until the lawyer and the shops have answered.
Phase: F7 of the 2027 roadmap, follow-up to `2026-12-19-f7-sellers-prices-design.md`. It closes two open findings in `docs/security-gates/F7-sellers.md`:
F7-d (feed rows match by variant id or GTIN only) and F7-e (one price per shop, variant and size, no history).
Rules that apply: `AGENTS.md` rules 3 (nothing invented), 4 (no scraping, permitted feeds only), 6 (no paid service) and 7 (personal data); CLAUDE.md for F7: "stale prices are never shown as current".

## Goal
1. Show how a price moved over the last weeks, honestly, from the prices our permitted feeds and admins confirmed. No promise about what the price will do.
2. Let a feed row that has no GTIN find its variant when brand, name and size agree exactly, and let a person decide the unclear ones.

Both parts stay on our own data. No new outbound call, no new source, no personal data.

## Part 1: price history

### 1.1 What is stored
A new table `catalog.offer_price_points`, one row per price change of one offer:

| Column | Meaning |
|---|---|
| id | bigint, identity |
| offer_key | the offer's stable key: variant id + seller id + size ml (the same triple the offers table already indexes) |
| price | decimal(10,2), TRY |
| seen_at | when a run or an admin confirmed this price first |
| source | `feed`, `affiliate` or `admin` (same values as `offers.source`) |

Rules:
- **Append on change only.** A run that confirms the same price adds nothing; it only refreshes `offers.checked_at` as today. One row is written when the price differs from the last stored point, and when the offer is first created.
- **Append-only.** Rows are never edited. An admin correcting a typo adds a new point; the wrong point is flagged `retracted` (a boolean) and ignored by the display. This keeps an audit trail without rewriting history.
- **Only accepted prices.** A row held by the 60 percent jump rule is not written until it is confirmed by an admin or by a second consecutive run with the same value. A rejected row is never written.
- **Offer key, not offer id.** Today `FeedImporter` removes offers a feed no longer lists and may create a new row later. Keying the history on variant + seller + size lets the line continue when the shop relists the same item. If the shop is deleted, its points are deleted with it (no orphan data).
- No personal data: shop, size and price only. `docs/DATA_PRIVACY.md` gets one line in the F7 row; nothing else changes.

### 1.2 Retention and size
- Keep **180 days** of points, plus the newest point older than that for each offer (so a long-flat price still has a starting value). A daily job in the existing retention worker deletes the rest.
- Size estimate: the importer allows 5,000 rows per run. Assume 20 shops x 5,000 offers = 100,000 offers, and a price that changes on average once every 10 days: 18 points per offer over 180 days, about 1.8 million rows, roughly 100 MB with indexes. Pilot size is thousands of rows. One index on (offer_key, seen_at) is enough.
- A shop that changes prices every hour could write 24 rows a day. Guard: at most **4 points per offer per day**; later changes that day replace the day's last point instead of adding a new one. Documented, tested.

### 1.3 What is shown
On the fragrance page, inside the existing "Where to buy" box, per offer and only when there is enough data:
- A small line "Lowest in the last 30 days: X TRY, highest: Y TRY" and the same for 90 days. Plain numbers and the dates the shop's price was first seen at that value. A simple text list or a tiny SVG step chart with a text table alternative (no colour-only meaning, axe clean).
- **Enough data** means: at least 3 points in the window **and** the first point at least 14 days old. Otherwise the box says "Price history is still building" and shows nothing else. "Not enough data" stays visible, as with rankings (F6).
- The current price is always the one from `offers`, with the existing freshness rule. A point is never shown as current.
- Hidden prices (older than 72 hours) show no history line either: history never keeps a hidden price on display.

What we never do:
- No "discount", "was X, now Y", "save N percent", "price drop" badge, "good deal" or "best time to buy" wording. Scentia does not know a list price, so it cannot claim a reduction.
- No "lowest price ever" claim. The longest claim is "lowest in the last 90 days among prices we saw", and only with enough data.
- No price alerts and no e-mail about prices in this phase (they need accounts and e-mail consent).
- Commission never changes what the history shows or how offers are ordered.

### 1.4 Legal and consumer-law cautions (needs lawyer review)
This is not legal advice and the design draws no legal conclusion. It lists what the lawyer must look at before any history is shown to the public:
- Turkish rules on price indications and "discount" or "campaign" claims in consumer advertising (the lawyer should check whether showing a past low or high next to a shop's current price can be read as a price claim by Scentia).
- Whether Scentia, as a comparison page and not a seller, takes on any duty when it shows a price a shop gave us, and what disclaimer wording is needed ("prices come from the shop and may have changed").
- EU rules on price reduction announcements and comparison tools, in case EU visitors are served (the first market is Turkey).
- Affiliate disclosure next to a list that also shows history (already a launch blocker, F7-a).
- Whether the shop's permission to use its feed also covers storing its past prices (a point to ask each shop in writing: "may we keep and display the prices you gave us for 180 days?"). If a shop says no, its history is not stored (a per-seller switch `keep_history`, default off, set by an admin only after the answer is recorded in `docs/INTEGRATIONS.md`).

This design therefore treats the whole of Part 1 as **launch-blocked by F7-a**: it can be built and tested behind a setting (`Prices:HistoryEnabled`, default false), and switched on only after the lawyer's review and the shops' answers.

## Part 2: matching beyond GTIN

### 2.1 What exists today
`FeedImporter` takes a row's `variantId` or `gtin`. A GTIN only matches when it is unique in our catalogue. Everything else counts as `Unmatched`. Most small shops have no GTIN in their feed and our catalogue has few GTINs, so most real rows would be unmatched.

### 2.2 Feed shape
The feed JSON gets two optional fields, `brand` and `name` (strings, max 100, same text rules as shop names: no control characters, no `<` or `>`). The parser keeps the five existing fields plus these two. Nothing else is stored; the raw feed is still never stored.

### 2.3 Matching steps, in this order
1. `variantId` exact (as today).
2. `gtin` exact and unique (as today).
3. **Exact normalised match**: `TextNormalizer` (the same normaliser catalog search uses: case, accents, Turkish i/dotless i, punctuation, spaces) on `brand` + `name`, then an exact comparison with `brand_name + fragrance_name` of **published** fragrances, plus the size (`sizeMl`) which must match a size we know for one variant of it, **and** the concentration word if present in the name ("edp", "eau de parfum", "extrait") must agree with the variant's concentration. Exactly one candidate → matched, source of match recorded as `name`. Zero or more than one → step 4.
4. **Fuzzy candidates**: for rows with no exact match, compute up to 3 candidates (normalised-name token overlap, edit distance, same brand required). These are **never linked automatically**. Each goes to the review queue with its confidence (0 to 1) and the reasons ("same brand, name differs by 'intense'").

Fuzzy never matches across brands. A candidate below confidence 0.6 is not queued at all (counted as `unmatched`).

### 2.4 Review queue (admin only)
New table `catalog.match_candidates`:

| Column | Meaning |
|---|---|
| id | guid |
| seller_id | the shop |
| row_key | hash of (shop, normalised brand, normalised name, size) so the same feed row never queues twice |
| feed_brand, feed_name, size_ml, url, price | the row as the shop gave it (already validated: price range, link on the shop's site) |
| candidate_variant_ids | up to 3, with confidence and reasons (JSON) |
| status | `pending`, `confirmed`, `rejected`, `expired` |
| decided_by, decided_at | the admin and time (admin id only, no extra personal data) |
| created_at | |

- **Human confirms**: the admin picks a candidate (or "none of these"). Confirming writes a **match rule**: `catalog.feed_matches` (seller_id, row_key, variant_id, created_by, created_at). From then on the importer uses that rule in step 3, before fuzzy matching, so the next run links the row by itself. The rule only links that shop's row; it does not teach the system a global alias.
- **Rejection memory**: "none of these" and "wrong match" store `rejected` with the row_key. A rejected row is not queued again unless its brand, name or size changes (the row_key changes). Rejection can be undone by an admin ("reopen").
- **Expiry**: a pending candidate that no run has listed for 30 days becomes `expired` and is deleted after 90 days.
- A confirmed match can be **revoked** at once (admin, password re-entry because it changes what visitors see); the offer it created disappears on the next run, the points are kept.
- Queue size cap: at most 2,000 pending per shop; beyond that new fuzzy rows are only counted. This stops a hostile or broken feed from flooding the admin.

## Part 3: data model, API, admin sketch, tests, abuse cases

### 3.1 Data model summary (EF Core migration, schema `catalog`)
- `offer_price_points` (section 1.1) with a check `price >= 50 and price <= 100000`.
- `feed_matches` (seller_id, row_key unique together, variant_id, created_by, created_at).
- `match_candidates` (section 2.4), unique on (seller_id, row_key).
- `sellers.keep_history boolean not null default false`.
- `feed_runs` gets two counters: `matched_by_name`, `queued`.

### 3.2 API
Public:
- `GET /api/v1/fragrances/{id}/offers` gets an optional `history` block per offer (only when `Prices:HistoryEnabled` is on and the data rule in 1.3 holds): `{ windowDays: 30|90, min, max, minSince, maxSince, points: n }`. Cached 5 minutes like today. Same anonymous allow-list entry, no new public endpoint.

Admin (admin policy; password re-entry for confirm and revoke, as for pausing a shop; every action in the audit log):
- `GET /api/v1/admin/matches?status=pending&sellerId=` list with candidates.
- `POST /api/v1/admin/matches/{id}/confirm` body `{ variantId }`, `POST /api/v1/admin/matches/{id}/reject`, `POST /api/v1/admin/matches/{id}/reopen`.
- `DELETE /api/v1/admin/feed-matches/{id}` (revoke).
- `PUT /api/v1/admin/sellers/{id}/history` body `{ keep: bool }` (password).
- `POST /api/v1/admin/offers/points/{id}/retract`.
All of them sit under `/api/v1/admin`, so the existing architecture and hardening tests that walk every admin route cover them.

### 3.3 Admin UI sketch
Extend `/admin/sellers`: a "Matches to review" tab. A table of pending rows (shop, feed brand and name, size, price) and, per row, a radio list of up to 3 candidates with confidence and reasons, plus "None of these". Confirm and reject buttons; confirm asks for the password. A second small table "Confirmed rules" with Revoke. Seller form gets a "Keep price history" switch (password, disabled until a note is saved that says where the shop's written answer is). English and Turkish, axe clean, no colour-only confidence (the number is printed).

### 3.4 Tests
- Price points: first offer writes one point; same price twice writes one; change writes a second; 5 changes in a day keep 4; held jump writes nothing until confirmed; retracted points are ignored; retention job keeps the newest older point; deleting the shop deletes its points.
- Display rules with a fake clock: no history under 3 points or under 14 days; 30 and 90 day min/max correct; hidden (over 72 h) price hides its history; setting off means no `history` field at all.
- Matching: exact normalised match with Turkish letters and accents; concentration and size disagreement does not match; two candidates with the same name queue instead of matching; fuzzy never auto-links (an assertion on the offers table); different brand never matches; a confirmed rule links the next run; a rejected row does not requeue; changed name requeues; revoke removes the offer; per-shop queue cap.
- Admin API: allowed and denied for every new route (anonymous 401, ordinary user 403, wrong password 403), audit log lines written.
- Web e2e with the mock API: queue tab, confirm with password, history line shown only with enough data, "still building" text otherwise.

### 3.5 Abuse and security cases (go into the gate report)
- **Feed poisoning to fake a low price history** (a shop lists 50 TRY for a day to claim "lowest in 90 days"): the 50 to 100,000 TRY range, the 60 percent jump hold, the 4-points-per-day cap and the enough-data rule limit it; an admin can retract points; a shop that does it is paused. The page says "among prices we saw", never "lowest ever".
- **Price spikes**: held by the jump rule, so they never enter the history; the old price keeps ageing and is hidden after 72 hours.
- **Injection in names**: `brand` and `name` use the same text rules as shop names; they are only ever compared after normalisation, stored as text in `match_candidates`, never concatenated into SQL (parameters only), rendered as text in the admin (React escaping, CSP unchanged). A name like `'; DROP TABLE` is just an unmatched string; tested.
- **Look-alike names to hijack a match** (a shop names a cheap perfume like a famous one so the exact step links it to the wrong variant): exact step needs brand + name + size + concentration to agree; fuzzy needs a human; a human sees the shop's own link and price next to the candidate; confirm is per shop, so one shop's mistake never links other shops.
- **Queue flooding**: per-shop cap, row_key de-duplication, expiry.
- **Admin misuse**: password for confirm, revoke and history switch; audit log; a hijacked session cannot silently re-point offers.
- **History used as a hidden claim**: wording rules in 1.3 are tested as i18n keys (a test fails if a key contains "discount", "save", "deal"-type words in en or tr).
- **Data volume**: retention job and the daily cap (1.2).
- **No personal data** is added; `docs/DATA_PRIVACY.md` gets the table names in the F7 row.

## Plan (after approval; one pull request from `main`, commits per slice)
1. Migration and `OfferPricePoints` writer inside `FeedImporter` and admin offer entry, with the daily cap and retention job, tests (setting `Prices:HistoryEnabled` off).
2. History block in the offers endpoint and the web box, text alternative, i18n, e2e.
3. Feed shape (`brand`, `name`), exact normalised matching, `feed_runs` counters.
4. Review queue API and admin tab, rules, rejection memory, revoke.
5. Gate report F7 update, `INTEGRATIONS.md` (history permission column per shop), `DATA_PRIVACY.md`, `ENVIRONMENT.md` (`Prices:HistoryEnabled`).

## 8. Questions for the owner
1. **Build history now, show it later?** Build it behind a switch that stays off until the lawyer and the shops have answered (recommended), or wait to build until the review is done?
2. **Window and wording**: 30 and 90 day lowest and highest, with the words "among prices we saw" (recommended), or a simple chart only, or no history at all?
3. **Enough data**: at least 3 price points and 14 days before anything is shown (recommended), or stricter (5 points, 30 days)?
4. **Retention**: keep 180 days of points (recommended), or 90 days, or one year?
5. **Ask each shop about history**: add the question "may we keep and show your past prices for 180 days" to your outreach and keep history off for shops that did not say yes (recommended), or treat the feed permission as covering it?
6. **Matching**: exact normalised brand + name + size + concentration may link by itself, everything fuzzy needs a human click (recommended), or every name match needs a human click at first?
7. **Fuzzy threshold**: queue candidates from confidence 0.6 (recommended), or only 0.8 and above to keep the list short?
8. **Who reviews**: any admin may confirm matches (recommended for the pilot, with the password), or only you?
9. **Price alerts**: stay out of scope until accounts have e-mail consent (recommended), or plan them next?

### Owner's answers (2026-12-20)
All nine recommended answers were approved:
1. History is built now behind a switch that stays off until the lawyer and the shops have answered.
2. 30 and 90 day lowest and highest, worded "among prices we saw"; never "lowest ever", "discount" or "was X now Y".
3. Shown only with at least 3 points and a first point at least 14 days old.
4. Points are kept 180 days (plus the newest older point).
5. History is stored only for shops that said yes (`sellers.keep_history`, default off).
6. Exact normalised brand + name + size + concentration may link a row by itself; fuzzy candidates need a human click.
7. Candidates are queued from confidence 0.6.
8. Any admin may confirm, with the password.
9. No price alerts.

### What was built (differences from the text above)
- The setting is `Prices:HistoryEnabled` (not `Offers:ShowHistory`). Points are written for a shop as soon as an admin switches `keep_history` on for it, whatever the display switch says, so data builds up before the display opens; the public block needs both.
- The public block per offer is `history: { building, windows: [{ days, min, minSince, max, maxSince, points }] }`. The price in effect when a window began counts as a price we saw. The field is absent while the setting is off, the shop has no yes, or the price is hidden.
- Enabling `keep_history` needs a saved shop note (where the written answer is); disabling it deletes the shop's points.
- `match_candidates` has `last_seen_at`; `feed_matches` keeps the feed brand, name and size so the admin table can show them. Revoking a rule also marks its row rejected, so it is not queued again by itself (an admin can reopen it).
- A feed row needs a size to be matched by name; a row with a bad price or link is counted as rejected, not queued.
- Route differences: `POST /api/v1/admin/offers/points/{id}/retract` and `GET /api/v1/admin/fragrances/{id}/price-points` (to find a point to retract); every decision route takes the admin's password.
