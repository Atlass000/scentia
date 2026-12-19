# F6: Rankings and trends (design)

Status: proposal, waiting for owner approval. Do not code until the questions in section 8 are answered.
Phase: F6 of the 2027 roadmap. Builds on F5 (ratings, reviews, collections). Rules: `AGENTS.md` rules 1, 2, 3 and 7. CLAUDE.md: trust-weighted scores; "not enough data" stays visible.

## Goal
Show which fragrances people on Scentia rate highest, save most and are newly discovering, in a way that is hard to game and honest about thin data. Every number comes from real users of this site (AGENTS.md rule 3); nothing is seeded, bought or copied from another site.

## Scope

### 1. What is measured
- **Rating score** from F5 ratings: a Bayesian, trust-weighted average (below).
- **Saves** from favorites (Library) and public collections (Community): the number of distinct people who saved the fragrance, counted once per person however many lists it is on.
- **Momentum** for "rising": saves and new ratings of the last 7 days compared with the 28 days before.
- Not measured in v1: search queries (privacy, and the finder is quota-limited), page views, prices (F7), anything from another site.

### 2. Trust-weighted rating score
- Each user counts once per fragrance (already enforced by the data model).
- A rating's weight depends on how established the account is: under 7 days 0.5, under 30 days 0.75, older 1.0. Accounts that are locked or deleted count 0.
- Burst brake: if more than 10 ratings arrive on one fragrance within 24 hours and more than 70 percent of them come from accounts under 7 days old, the young-account ratings of that burst weigh 0.2 (review bombing and boosting). The brake is a rule, not a manual decision, and is logged.
- Bayesian average: `score = (C * m + sum(weight * stars)) / (C + sum(weight))` with `m` the weighted mean of all ratings on the site and `C = 10`. One loud rating cannot move a fragrance far from the site mean.
- Confidence label from the weighted number of raters: under 5 "not enough data" (no score shown), 5 to 19 "early", 20 to 49 "fair", 50 and more "solid". The label is always shown next to the score and the exact formula is published on a "How we calculate" page.

### 3. Rankings
- **Top rated**: at least 10 weighted raters (decision 8.1), ordered by score, ties by raters then name.
- **Most saved**: distinct savers in the last 30 days (favorites plus public collections), at least 10 distinct people.
- **Rising**: growth of the 7-day momentum against the 28-day baseline, only for fragrances with at least 10 events in the 28 days; shows direction, not a made-up percentage.
- Lists per family and per brand page, 20 per page, same thresholds. A list with too few qualifying fragrances says "not enough data yet" instead of padding with weak entries.

### 4. Privacy
- Only aggregates leave the module. No list shows who rated or saved. A count is shown only from 5 distinct people (k-anonymity); below that the page says "fewer than 5".
- No new personal data is stored: the score table holds fragrance id, numbers and a timestamp. `docs/DATA_PRIVACY.md` gets a line saying so; erasing a user changes the aggregates at the next run.

### 5. Architecture
- New port in `Scentia.Contracts`: `IFavoriteStats` (implemented by Library: distinct savers per fragrance for a time window, no user ids). Community already owns ratings and collections. The module references only Contracts (architecture tests enforce it).
- A nightly hosted job (same pattern as `RetentionWorker`) computes everything into table `community.fragrance_scores` (fragrance id, raters_weighted, score, confidence, savers_30d, momentum, updated_at) and writes one log line with counts. Pages read the table, never compute on the request. A run is idempotent and can be repeated.
- `GET /api/v1/rankings?kind=top|saved|rising&family=&brand=&page=` is public, rate limited with the `public` policy, cached for 5 minutes, and added to the anonymous allow list in the architecture test.
- The existing fragrance summary gets `score`, `confidence` and `saversLabel` next to the plain count; the plain average stays for transparency until the owner decides to drop it.

### 6. Web
- `/{lang}/rankings` with three tabs (top rated, most saved, rising) and the "not enough data" state; "How we calculate" at `/{lang}/rankings/method`; family and brand pages get a small list. The fragrance page shows score and confidence label. English and Turkish, axe clean, keyboard usable, no colour-only meaning. Rankings pages are indexable (they hold only aggregate data).

### 7. Security (Red/Blue gate: `docs/security-gates/F6-rankings.md`)
Vote rings and fake accounts (weights, burst brake, thresholds), score manipulation by deleting and re-adding ratings (one rating per user, weight by account age, not by edit count), de-anonymising a single rater from a small count (k = 5), cache poisoning and cheap abuse of the public endpoint (rate limit, read from table, fixed query parameters validated against allow lists), integer overflow and division by zero in the formula (property tests), job failure leaving stale scores (the page shows the update time and the job logs failures).

## Out of scope
Personalised rankings (F4 already does "For you"), prices and sellers (F7), search-query trends, editorial lists, badges for users, notifications.

## 8. Questions for the owner
1. Minimum raters before a fragrance can appear in "Top rated": 10 (recommended; the gate fails open to "not enough data") or 5?
2. Count favorites and public collections as "saves" (recommended), or ratings only in v1?
3. Publish the exact formula and thresholds on the "How we calculate" page (recommended: it builds trust and the weights are not secret anyway), or keep them private?
4. Trend window: 7 days against 28 days (recommended), or 30 against 90?
5. Rankings per family and brand in v1 (recommended), or only a global list?
6. Nightly computation (recommended, simple, cheap) or hourly?

## Plan (after approval, slices; open each PR from `main`, never stacked)
1. Scoring rules, `IFavoriteStats`, score table and nightly job, with property tests and a small golden file. 2. Rankings API, summary fields, architecture test entries. 3. Web: rankings pages, method page, fragrance page score, e2e. 4. Red/Blue gate report and `DATA_PRIVACY.md` line.
