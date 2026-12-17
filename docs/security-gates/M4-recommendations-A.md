# Security gate: recommendation engine, slice A (ranking v2, filters, similar)

Red team / blue team by the same team on our own code. Not an independent penetration test (that is M7).

| # | Attack (red) | Defence (blue) | Evidence |
|---|---|---|---|
| RT-RA-a | Injection or oversized input through the new `avoid`, `intensity`, `season` parameters | Every value is checked against the fixed note list or a fixed enum; lengths and counts are capped (10 avoided notes, 400 characters); invalid input is a 400 and never reaches a source or counts as a search | `Bad_filter_input_is_a_400_and_never_reaches_a_source` (8 cases incl. numeric enum values) |
| RT-RA-b | Skip the avoid filter by sending a wanted and an avoided note | Rejected with 400; the exclusion is applied on the server in the ranker, not in the browser | API test, `Notes_to_avoid_exclude_a_fragrance_whatever_the_tier` |
| RT-RA-c | Copy the whole catalog through `/similar` | Public read rate limit, at most 12 results per call, no paging, candidates capped at 500 | Endpoint code, `RateLimit:PublicPerMinute` |
| RT-RA-d | Path tricks in the `similar` id | Same id pattern as the fragrance page, 404 otherwise | `Similar_of_an_unknown_or_hidden_fragrance_is_a_404` |
| RT-RA-e | Stored or reflected script through a similar fragrance's name | Names are rendered as text by React; no HTML is injected | e2e: `the fragrance page lists similar fragrances and escapes their text` |
| RT-RA-f | The estimates mislead users (data we did not get shown as fact) | Intensity only from a source-given concentration, season from a published rule, both labelled "estimated" in the UI and API names; unknown stays unknown and is not used to hide a result | Unit tests for every rule; i18n text `finder.filterNote` |

Cost of a search is unchanged: the new reads use our own database only. New personal data: none.
Open: season rules are a coarse heuristic; feedback from pilot users should tune them (the table is in docs/GLOSSARY.md).
