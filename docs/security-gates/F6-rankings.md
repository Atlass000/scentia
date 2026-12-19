# F6 gate report: rankings and trends (trust-weighted scores)

Date: 2026-12-19. Scope: `apps/api` (`Scentia.Community` scoring and rankings, `Scentia.Library` and `Scentia.Identity` ports, `Scentia.Contracts`), `apps/web` (`/{lang}/rankings`, `/{lang}/rankings/method`, score line on the fragrance page).
Design: `docs/superpowers/specs/2026-12-19-f6-rankings-trends-design.md` (approved: recommended settings). Built as one pull request in three commits (scoring and job, API, web), because the slices depend on each other.

## What was built
- Scoring rules (`ScoreRules`, pure functions): account-age weights 0.5 / 0.75 / 1.0, weight 0 for a deleted account, burst brake (more than 10 ratings of one fragrance in 24 hours and more than 70 percent from accounts under 7 days old: those ratings weigh 0.2), Bayesian average with C = 10 against the weighted site mean, confidence labels (under 5 none, 5 to 19 early, 20 to 49 fair, 50 and more solid; no score is shown under 5).
- Nightly job `community-scores` (runs with the retention tasks, idempotent, table replaced in one transaction): fills `community.fragrance_scores` from ratings, favorites (new `IFavoriteStats` port in Library) and public, unhidden collections. Account ages come from a new `IAccountAges` port in Identity. Momentum counts distinct people.
- `GET /api/v1/rankings?kind=top|saved|rising&family=&brand=&page=`: public, `public` rate limit, cached 5 minutes, parameters checked against an allow list. Thresholds: top needs 10 weighted raters, saved 10 savers in 30 days, rising 10 people in 35 days with the last 7 days at least 25 percent faster per day. An empty list says "not enough data" and is not padded.
- Fragrance summary now also carries `score`, `confidence`, `savers` and the update time. Counts below 5 people are `null`.
- Web: rankings page with three tabs, "How we calculate" page with the exact rules, score line with confidence label on the fragrance page, header link and sitemap entries; English and Turkish; axe clean.
- Privacy: `docs/DATA_PRIVACY.md` has a row; the score table holds no user id.

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F6-a | Boosting with a burst of fresh accounts | young-account ratings in the burst weigh 0.2; a mixed window with many old accounts is not braked; unit tests |
| RT-F6-b | Few perfect ratings to reach the top | the prior (C = 10 at the site mean) keeps 5 perfect ratings between the mean and 4.0; under 5 weighted raters no score; top list needs 10; tested |
| RT-F6-c | Fake or deleted accounts | accounts that do not exist weigh 0 (refresh test: 6 ratings, weight 0, no score) |
| RT-F6-d | One member inflating "saved" and "rising" by adding a fragrance to many collections | savers and momentum count distinct people; tested with five public collections of one member |
| RT-F6-e | Reading who rated or saved from small counts | no user id in the table or the API; counts under 5 are hidden (`savers` null, `fewer than 5` in the page); tested |
| RT-F6-f | Odd or hostile query parameters | unknown kind, markup, SQL-looking text and over-long filters answer 400; page numbers are clamped; tested |
| RT-F6-g | Formula crashes (empty input, NaN mean, stars out of range, division by zero) | 500 random inputs keep the score finite and between 1 and 5; stars are clamped; tested |
| RT-F6-h | Hammering the public endpoint | `public` rate limit, answers read the small score table, never compute on the request |
| RT-F6-i | Stale scores after a failed run | the table is replaced in one transaction, so a failure keeps the old rows; the page shows the update time |

## Blue team
No new package, cookie, header or outside call. One new anonymous endpoint (`GET /api/v1/rankings`) is in the architecture allow list. The job and ports follow the module rules (Contracts only). Rankings pages hold only aggregates, so they are indexable.

## Open findings
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F6-a | Fixed 2026-12-19: ratings of accounts an admin locked weigh 0 (`IAccountAges` leaves them out; test `Ratings_of_accounts_an_admin_locked_weigh_nothing`) | Closed | short sign-in lockouts (minutes) do not count as locked |
| F6-b | Family and brand filters now have lists on /rankings (options come from the unfiltered list). The filter still runs on the best 500 candidates | Low | partly fixed; per-brand pages can follow when the catalog has enough rated fragrances |
| F6-c | The job loaded all ratings into memory | Low | **Fixed for ratings.** Ratings are read in batches of 500 fragrances (keyset paging), twice: once for the site mean, once for the scores; a test checks that small batches give the same scores as one big batch. The last 35 days of saves are still held in memory, one row per save, which stays small. |
| F6-d | The average without trust weights is still shown beside the score | Info | owner decides whether to drop it |
| F6-e | Rankings are empty until real members rate and save; nothing is seeded (AGENTS.md rule 3) | Info | expected |

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 520 passed (rules, job, endpoint, red team, architecture).
Web: lint, `tsc --noEmit`, `check:i18n` (630 keys), `check:contrast`, `build`, full Playwright suite (130 tests, axe and CSP checks on the new pages) pass.
Not run here: Lighthouse budgets (run in CI) and the job against a large data set.
