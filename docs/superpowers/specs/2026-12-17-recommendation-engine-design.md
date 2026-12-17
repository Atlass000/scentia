# Recommendation engine design (M4 follow-up)

Status: proposal, waiting for owner approval. Owner choice (2026-12-17): ranking v2, filters, similar fragrances **and** personal
recommendations from favorites. No paid service, no machine learning, no new stored personal data.

## Today
`Ranker` scores a fragrance by the picked notes it contains (exact note 3 points, another note of the same family 1 point).
The finder hides intensity and season. There is no way to say "not this note", no "similar" and no personalisation.

## Principles
- **Explainable**: every result can say why (matched notes, same-family notes, shared accords). No black box.
- **No fabricated content** (AGENTS rule 3): we show only what a source gave, or a value we derive by a published rule and label as
  "estimated from notes". Missing data stays missing.
- **No new personal data**: recommendations are computed on request from the user's favorites; nothing is stored.
- **Same limits**: the search quota and plan limits stay as they are; new reads are only rate limited.

## Slice A: ranking v2, avoid-notes, filters (Catalog module)
- **Tier weights**: an exact note counts 3 points times a tier factor: top 0.8, heart 1.0, base 1.0, untiered 0.9 (heart and base
  define how a fragrance lives on skin; top notes fade first). Same-family stays 1 point.
- **Accord bonus**: up to +10 % when the fragrance's source-given accords match the families of the picked notes (accord names are
  normalised like notes; unknown accords are ignored).
- **Avoid notes** (`avoidNoteIds`, at most 10): a fragrance containing any avoided note in any tier is left out. Hard exclusion,
  because "I hate oud" must be reliable. Avoided notes may not also be picked (400).
- **Intensity** (`intensity=light|moderate|strong`): derived from the source-given concentration (cologne = light, eau de toilette =
  moderate, eau de parfum / parfum / extrait = strong). Shown as "from concentration". A fragrance with no concentration is never
  hidden by the filter but shows no intensity.
- **Season** (`season=spring|summer|autumn|winter`): estimated from the families of its notes by a fixed table kept in
  `docs/GLOSSARY.md` (citrus, fresh: spring/summer; floral: spring; woody, chypre, fougere: autumn; oriental, gourmand: autumn/winter).
  Always labelled "estimated from notes", never presented as a fact. Unknown stays unknown and is not filtered out.
- API (as built): the existing `GET /api/v1/fragrances/search` gains optional `avoid` (comma list, max 10), `intensity` and `season` query
  parameters, validated against fixed lists; results gain `intensity` and `seasonsEstimated` (shared accords were left out of the answer).
- Web: finder gets "notes to avoid" chips and two selects; result cards show why it matched. en + tr strings.

## Slice A2: similar fragrances
- `GET /api/v1/fragrances/{id}/similar?limit=6` (default 6, max 12), anonymous, public rate limit, database only (no outside source,
  so no search quota). Score = tier-weighted Jaccard over note ids (weight 0.8) plus accord overlap (0.2); the fragrance itself and
  hidden ones are excluded. Fragrances with fewer than 3 notes return an empty list rather than a weak guess.
- Web: a "Similar fragrances" row on the fragrance page.

## Slice B: "For you" from favorites (Contracts + Library + Catalog + web)
- Catalog may not reference Library, so `Scentia.Contracts` gets `IFavoriteSource.GetFavoriteIdsAsync(userId)`, implemented by Library.
- **Taste profile** (built per request, never stored): note frequency over the user's favorites, tier-weighted; the top 12 notes.
  Candidates are ranked by weighted overlap with that profile; favorites themselves are excluded, and a result needs at least two shared
  notes (one shared note is too thin a reason) and a score of 0.1.
- `GET /api/v1/me/recommendations?limit=10` (max 20): signed in, `me` rate limit. With no favorites it returns an empty list and the page
  explains that saving a few favorites unlocks it. Every plan can use it: it reads our own database only and costs no search.
- Web: `/{en,tr}/for-you`, linked from the account menu. Each card says "because you saved X and Y" (the favorites that contributed most).
- Privacy: no new table, so `docs/DATA_PRIVACY.md` only gets a line; export and erase already cover favorites.

## Tests and gate
- Ranker golden tests (fixed catalog fixture, expected order for 10 queries), avoid-note and filter cases, tier weights,
  "unknown data is not fabricated" cases.
- API tests: validation limits, 401 for `/me/recommendations`, one user never influences another user's list, similar of unknown id = 404.
- e2e on the mock API plus axe on the new page; i18n check stays at equal keys.
- Red/Blue notes: scraping the catalog through `similar` (rate limit, max 12, no pagination), avoid-note filter bypass (server-side), user id never taken from input.

## Delivery
PR 1: slice A + A2 (Catalog and finder). PR 2: slice B. Each with its own CI and a short gate note; merged after the owner's approval.

## Out of scope
Machine learning, collaborative filtering (needs many users first), season or intensity shown as facts, paid data sources.
