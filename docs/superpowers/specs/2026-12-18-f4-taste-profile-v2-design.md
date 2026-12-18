# F4: Taste profile v2 and explainable recommendations (design)

Status: proposal, waiting for owner approval. No code until approved.
Phase: F4 of the 2027 roadmap. Builds on the recommendation-engine design (`2026-12-17-recommendation-engine-design.md`, merged) and F2 (v2 catalog).

## Goal
A signed-in user can tell Scentia what they like in a few taps ("easy mode") or in detail, and every recommendation says in plain words why it was chosen.
No black box, no machine learning, no paid service, no generated text: reasons are built from fixed templates over data we hold.

## Today
"For you" builds a taste profile on each request from the user's favorites (never stored) and ranks by note overlap. It cannot take "I like X" or "never Y" without saving a favorite, and the reason is only "because you saved A and B".

## Scope

### 1. Stored taste profile (opt-in, new personal data)
- Table `library.taste_profiles` (one row per user): liked notes (max 20), avoided notes (max 20), liked families (max 6), preferred strength (`light`, `moderate`, `strong`, or none), seasons (max 4), `updated_at`. Values are ids from our own vocabulary only; no free text, so nothing personal can be typed in.
- Endpoints (signed in, `me` rate limit): `GET /api/v1/me/taste`, `PUT /api/v1/me/taste` (validated against the vocabulary, a note cannot be both liked and avoided), `DELETE /api/v1/me/taste`.
- Library implements `IUserDataEraser` and `IUserDataExporter` for it; `docs/DATA_PRIVACY.md` gets the new row in the same PR (purpose: personalised recommendations; retention: until the user deletes it or the account).
- Recommendations work without a stored profile (favorites only), exactly as today.

### 2. Easy mode (quiz)
- Five questions: when you wear it (daily, evening, special), season, strength, scent families you like (fresh, sweet, woody, floral, spicy), and what you dislike (up to three families).
- `POST /api/v1/me/taste/quiz` takes the answers (fixed option ids) and returns a suggested profile. It saves nothing: the user reviews it, edits it and presses save. The mapping from answers to notes and families is a fixed table in the code, listed in `docs/GLOSSARY.md`.

### 3. Scoring v2 (Catalog `Recommender`)
- Inputs: favorites (as today, implicit weight 1.0 per note) plus stored liked notes (weight 1.5) and liked families (0.5 per matching note).
- Avoided notes and avoided families are hard exclusions, in any tier. This is checked on the server for every result.
- Strength and season: a stored preference narrows the list the same way the finder filters do; unknown values are never filtered out and never invented (rules from the first design).
- Diversity: at most two results per brand in a page of ten, so one house cannot fill the list.
- Weights live in one options class and in `docs/GLOSSARY.md`; changing them needs the evaluation set below to pass.

### 4. Explanations
- Each result carries a list of structured reasons, never free text: `shared_notes` (note ids), `liked_note`, `liked_family`, `similar_to_favorite` (fragrance ids), `matches_strength`, `matches_season` (labelled "estimated"), and `avoids_respected` (the avoided notes it does not contain).
- The web renders each reason from en and tr templates ("Has Oud and Amber, which you like"). Reasons about estimates say so. A result with no reason is not returned.

### 5. Web
`/{en,tr}/for-you` gets a "Your taste" panel (chips for liked and avoided notes, family and strength selects, delete button) and the quiz as a stepper that works with keyboard only; reason lines on every card.

### 6. Evaluation set (CI)
- 50 synthetic profiles (fixtures, not real users) across families, strengths, with and without favorites, and with tricky cases (one liked note, many avoided notes, an avoided note that most of the catalog contains).
- Tests assert, against a fixed catalog fixture: zero avoided-note violations; every result has at least one reason; no more than two per brand in the top ten; top-5 overlap with the stored golden list at or above 0.6 (so a weight change is a visible, reviewed diff of the golden file); results never include the user's own favorites.
- The set runs in the normal API test job (no network, no database beyond what tests already use).

## Not in F4
Learning from clicks, collaborative filtering ("people like you"), free-text taste descriptions (F8), ratings (F5).

## Security and privacy
- New personal data, so: privacy table, export, erase and a retention line (see 1). Taste data is never returned to another user and never in logs.
- All `/me/taste*` endpoints sit under the signed-in, rate-limited `me` group; the user id comes from the session only. Tests cover 401, one user never seeing another user's profile, over-limit lists, unknown ids, and a note both liked and avoided.
- Abuse: quiz and profile writes are rate limited like other `me` writes; list sizes are capped so a profile cannot become a storage channel.
- Red/Blue gate report `docs/security-gates/F4-taste-profile.md`.

## Slices
1. Contracts, Library table and migration, `GET/PUT/DELETE /me/taste`, eraser and exporter, privacy doc, tests.
2. Quiz mapping and `POST /me/taste/quiz`, glossary table, tests.
3. Scoring v2, diversity, structured reasons, evaluation set with golden file.
4. Web: taste panel, quiz stepper, reason lines (en and tr), e2e and axe.
5. Gate report and PR.

## Questions for the owner
1. Store the taste profile only when the user presses save (recommended), or also keep the last quiz answers?
2. Should recommendations stay available to every plan, as today (recommended), or should the stored profile be a paid feature?
3. Is a five-question quiz right, or shorter (three)?

## F4 gate
Evaluation set green with zero avoided-note violations; every recommendation explainable; privacy, export and erase updated and tested; Red/Blue report with no open Critical or High; owner approval.
