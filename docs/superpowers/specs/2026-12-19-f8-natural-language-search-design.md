# F8: Natural-language search (design)

Status: approved by owner (recommended settings, 2026-12-19). As built: free rule-based parser (EN + TR) only, no LLM; golden set of 43 sentences (not 100); `GET /api/v1/catalog/ask` uses the public rate limit and no search quota; no anonymous unknown-word counting was built (unknown words are only returned to the caller, so no `DATA_PRIVACY.md` row); a sentence with only season, intensity or audience asks for a note instead of guessing; negated season, intensity, audience or house is reported as not understood.
Phase: F8 of the 2027 roadmap. Needs ADR-031 (in `docs/DECISIONS.md`, proposed) because ADR-011 says no LLM for facts. Rules: `AGENTS.md` rules 3 and 6.

## Goal
A visitor can type a sentence in English or Turkish ("woody and warm for winter evenings, no vanilla", "yazlık, taze, ofis için, odunsu olmasın") and get real catalog fragrances, with a clear line showing what Scentia understood, that the visitor can correct. Nothing is invented: a model, if one is ever used, only reads the sentence and never writes an answer.

## Scope

### 1. The structured query
The one query shape that finder and catalog search already speak, plus what the sentence can add:
- notes to include (from `notes.json`, with Turkish and English names), notes to avoid, families (woody, floral, fresh, oriental and so on), season (warm, cold, all year), time of day or occasion (evening, office, date, sport), audience (women, men, unisex), concentration, house, and "like <fragrance>" (uses the existing similar-fragrance logic).
- A word that maps to nothing is shown as "not understood" and ignored; it never turns into a guess.

### 2. Step 1: the rule-based parser (recommended, free)
- Normalise text (lower case, Turkish diacritics folded the same way `TextNormalizer` already does), split into words and short phrases.
- Dictionaries owned by us in English and Turkish: note names and synonyms ("oud", "ud", "agarwood"), family words ("woody", "odunsu"), mood and occasion words mapped to our existing estimated season and intensity fields ("cozy", "sıcak", "winter", "kış"), negation words ("no", "without", "olmasın", "-sız", "-siz") that flip the next note to "avoid".
- Output: the structured query, a list of understood parts, a list of unknown words, and a confidence of "understood all", "understood part" or "understood nothing".
- Deterministic, testable with a golden set of 100 sentences per language, fast enough to run on every keystroke pause, and no text leaves Scentia.

### 3. Step 2: optional model help (off by default, separate approval)
Only if the owner approves the cost and the privacy line later: the sentence is sent to a model with a fixed instruction "return the structured query as JSON from this vocabulary, nothing else". The answer is validated against the vocabulary and the schema; unknown notes or families are dropped; the model never sees the catalog, never names a perfume, and its text is never shown. No account data, no user id and no history go with the sentence. A daily budget cap and a kill switch (`Search:Understanding:Provider=rules`) are part of the change. Prompt injection cannot do harm because the only output that is used is a filtered JSON of known ids.

### 4. Results and quota
- Results come from the existing ranking over our own database (same code as catalog search and the finder). Results never trigger a call to an outside source.
- The page shows "We understood: [woody] [warm] [winter] [not: vanilla]" as a list. As built, the list is read-only (no removable chips yet) and the box is only on the catalog page, not the finder.
- Anything unmatched: "We did not understand: …", with a link to the note picker.
- Quota: decision pending in section 8; the parser itself costs nothing, so the recommendation is that the sentence box is part of the public catalog search (no quota), because it only reads our own database.

### 5. Privacy
- The sentence is not stored by default (no search log). Optionally, anonymised counts of *unknown words* (no user id, no full sentences) help us grow the dictionary; that needs an owner decision (question 4) and a line in `docs/DATA_PRIVACY.md`.
- Step 2 would send the sentence to a third party: a new row in `docs/INTEGRATIONS.md` and the privacy page before it is ever switched on.

### 6. Architecture
- `Scentia.Catalog` gets `QueryUnderstanding` (interface with `RulesUnderstanding` now; the model-backed one only after approval) and `GET /api/v1/catalog/ask?q=&lang=`: public, `public` rate limit, cached for identical queries, query at most 200 characters, in the architecture allow list. It returns the understood parts, the unknown words and the first page of results.
- Web: a search box at the top of `/{lang}/catalog` and on the finder page, chips, English and Turkish, axe clean, keyboard usable, no colour-only meaning.

### 7. Security (Red/Blue gate: `docs/security-gates/F8-natural-language-search.md`)
Long or hostile input (length cap, no regex backtracking: tokenise with fixed rules), injection into SQL, markup or the model prompt (parameterised queries; chips rendered as text; step 2 output is filtered JSON only), dictionary abuse to dodge filters (the dictionary is read-only data), cost abuse (public rate limit, cache; step 2 has a daily cap), privacy leaks (no sentence stored or logged, request logs carry no query text), unfair or biased wording (neutral dictionaries, reviewed), "no results" honesty (empty result says so, never fills with weak matches).

## Out of scope
Chat or follow-up questions, free-form answers, "describe the perfume I smell", image search, personalised memory of past sentences, any model-written text.

## 8. Questions for the owner
1. **Parser first**: ship the free rule-based parser now and decide about a model later (recommended), or wait for a model?
2. **Languages**: English and Turkish only for v1 (recommended; same as the site), or add more later through the dictionary files?
3. **Quota**: the sentence box is part of public catalog search without a quota because it only reads our database (recommended), or it counts against the finder quota?
4. **Learning from unknown words**: store anonymous counts of unknown words, no sentences and no user ids, to improve the dictionary (recommended), or store nothing at all?
5. **Model (step 2) later**: agree now that it needs its own approval with a monthly budget cap and a privacy line (recommended), or drop it from the plan?
6. **Where**: search box on the catalog page and the finder (recommended), or a separate page?

## Plan (after approval, one pull request from `main`, commits per slice)
1. Dictionaries (notes, families, moods, negations in EN and TR) and the parser with the 200-sentence golden set. 2. `ask` endpoint, caching, architecture entry, tests. 3. Web box, chips and e2e. 4. Gate report and docs.
