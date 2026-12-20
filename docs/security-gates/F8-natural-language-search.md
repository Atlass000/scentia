# F8 gate report: natural-language search

Date: 2026-12-19. Scope: `apps/api` (`Scentia.Catalog` `QueryUnderstanding`, `GET /api/v1/catalog/ask`), `apps/web` (search box on the catalog page; the finder page does not have it yet).
Design: `docs/superpowers/specs/2026-12-19-f8-natural-language-search-design.md` (approved: recommended settings). ADR-031 accepted. Built as one pull request.

## What was built
- `QueryUnderstanding.Understand`: pure, rule-based reader for English and Turkish. Note names and aliases come from the existing vocabulary; families, seasons, intensity and occasion words, audience and niche/designer words come from built-in dictionaries. Handles negation ("without", "no", "olmasin", "-siz/-suz") and common Turkish endings. Input is cut at 200 characters.
- Public `GET /api/v1/catalog/ask?q=&lang=`: `public` rate limit, cached 5 minutes, in the architecture allow list. It returns what was understood, the words it did not understand (at most 10) and a level (`all`, `partial`, `needs_note`, `none`). Results come from our own catalog and ranking only; no outside source, no search quota, no history.
- The sentence is never stored or logged. No model and no network call is involved.
- Web: search box on /catalog with a list of what was understood (each part has a remove link; the API takes `skip=` keys such as `-note:vanilla`, at most 10, 60 characters each), English and Turkish, axe clean.

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F8-a | Prompt-injection text ("ignore previous instructions") | no model exists; the words become unknown words and no criteria (`Hostile_text_is_just_unknown_words`) |
| RT-F8-b | SQL and script text in the sentence | no query is built from raw text; answer is 200 with level `none` (`Hostile_text_is_harmless`) |
| RT-F8-c | Very long input and thousands of words | over 200 characters is refused (400); the parser caps unknown words at 10 (`Long_input_is_capped_and_unknown_words_limited`) |
| RT-F8-d | Empty or blank question, bad language | 400 (`Empty_question_is_rejected`, `Too_long_question_and_bad_language_are_rejected`) |
| RT-F8-e | Contradictory sentence ("vanilla, no vanilla") | the note is avoided, the safer reading (`Wanted_and_avoided_note_is_avoided`) |
| RT-F8-f | Two seasons or two audiences in one sentence | not guessed; reported as unknown (`Two_seasons_are_not_guessed`) |
| RT-F8-g | An avoided note still appearing in results | removed by the ranker's hard exclusion (`Avoided_note_removes_fragrances_that_contain_it`) |
| RT-F8-h | Season-only sentence made to look like an answer | level `needs_note` and no results (`Season_only_asks_for_a_note_instead_of_guessing`) |
| RT-F8-i | Anonymous use | allowed by design, behind the public rate limit; architecture test lists the route |

## Blue team
No new package, cookie, header, table or outbound call. One new anonymous endpoint, in the architecture allow list. Nothing personal is read or kept: the sentence is processed in memory and dropped. Any later LLM step needs its own owner approval, a cost and privacy line, and the AI policy in `docs/SECURITY_ASVS.md`.

Tests: `QueryUnderstandingTests` and `NaturalLanguageSearchTests`. Totals on this branch: 606 API tests and 137 Playwright tests pass; web lint, tsc, i18n, contrast and build are clean.

## Open findings
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F8-a | Golden set has 87 sentences (design said about 100) | Low | partly fixed: 44 added with fixes for "nothing heavy", "ama" (Turkish "but"), "oryantal", "okyanus", "cold", plural "evenings", "nights", "days", "notes"; grow it further from real misses |
| F8-b | Rule-based limits: no spell correction, no synonyms beyond the dictionaries, negated season, intensity, audience or house is not supported (reported as unknown) | Low | extend dictionaries; revisit a model only with owner approval |
| F8-c | No anonymous counting of unknown words was built, so we cannot see which words visitors miss; `DATA_PRIVACY.md` needs no new row | Info | add counts only (no sentences, no user ids) if the owner wants them, with a DATA_PRIVACY row |
| F8-d | A sentence with only season, intensity or audience gets no results and asks for a note | Info | fixed as far as honest: still no results and level `needs_note`, but the answer now carries up to 6 `suggestions`, the notes most common in published fragrances that fit the words (season and intensity stay estimates; nothing is invented; empty when no fragrance fits). Tests `Season_only_suggests_notes_...`, `A_sentence_with_a_note_or_nothing_understood_has_no_suggestions` and an e2e |
| F8-e | Rate limit is the shared `public` policy, not a stricter one | Low | tighten if abuse is seen |
| F8-f | The optional LLM step (ADR-031 step 2) is not built and needs separate owner approval, cost and privacy line | Info | decision for the owner |
