# F4 gate report: taste profile v2 and explainable recommendations

Date: 2026-12-18. Scope: `apps/api` (Scentia.Library taste profile, Scentia.Catalog recommender, Scentia.Contracts), `apps/web` (`/for-you`).
Design: `docs/superpowers/specs/2026-12-18-f4-taste-profile-v2-design.md` (approved by the owner: store profile and quiz answers, stored profile is a paid-plan feature, five-question quiz).

## What was built
- `GET/PUT/DELETE /api/v1/me/taste`: a stored profile of ids only (liked notes, avoided notes, liked families, strength, seasons, the five quiz answers). Reading is open to every signed-in user and says whether saving is allowed; saving needs a paid plan (`plan_required`, 403). A profile saved before a downgrade stays readable and is still used for recommendations; it cannot be changed until the plan is back (it can be deleted).
- `POST /api/v1/me/taste/quiz`: five fixed questions turned into a suggested profile by a fixed table (`docs/GLOSSARY.md`). No model, no free text, nothing stored; works for every signed-in user.
- Recommender v2: liked notes weigh more than favorites, liked families add a capped bonus, avoided notes are hard exclusions, strength and season narrow results only when the value is known (never guessed), at most two results per house, every result carries structured reasons and a result with no reason is dropped. Strength and season reasons are always marked as estimates.
- Web: taste panel and quiz on `/for-you` (en and tr), reason lines per result, axe checked.
- Privacy: new row in `docs/DATA_PRIVACY.md`; the taste profile is erased with the account and included in the JSON export (`IUserDataEraser`, `IUserDataExporter`).
- 50-profile evaluation set (`TasteEvaluationTests`, golden file `Golden/taste-eval.txt`).

## Red team (own code only)
| Id | Attack or abuse tried | Result |
|---|---|---|
| RT-F4-a | Anonymous access to any taste endpoint | 401 on all four, tested |
| RT-F4-b | Free user saving a profile (paywall bypass) | 403 `plan_required`, tested; the plan is read on the server, never from the request |
| RT-F4-c | Reading or overwriting another user's profile | The user id comes from the session only; tested with two users |
| RT-F4-d | Oversized or hostile input: unknown note or family ids, more than 20 notes, 6 families or 4 seasons, bad strength, ids with markup, quiz with wrong length or unknown answers | 400 with `errors`, nothing stored; ids are checked against the fixed vocabulary, tested |
| RT-F4-e | A note both liked and avoided | Rejected by the API (400) and by the form |
| RT-F4-f | Avoided note still recommended (through a liked family, a favorite or a similar fragrance) | Hard exclusion in the candidate lookup and in scoring; 50 profiles checked for zero violations |
| RT-F4-g | One house filling the page, or the user's own favorites coming back | At most two per house and favorites excluded, checked over all 50 profiles |
| RT-F4-h | Downgrade used to keep paid benefits or to lock the user out of their data | Profile stays readable and deletable, cannot be edited; tested |
| RT-F4-i | Script injection through note or fragrance names in the panel and reason lines | React escapes text; ids not in the vocabulary fall back to the id as text; the existing hostile-fixture e2e still passes |
| RT-F4-j | Enumeration or load through the quiz or the recommendations | All `/me*` endpoints are signed-in and use the `me` rate limit policy; the architecture test passes |

## Blue team
No new outside call, no new cookie, no new header. The profile holds only ids from our own vocabulary (no free text), so nothing in it can carry personal data typed by the user. Erase and export are tested. Request logs carry no profile content.

## Checks
API: `dotnet build -c Release` 0 warnings, `dotnet test -c Release` 426 passed (includes the evaluation set and the architecture tests).
Web: lint, `tsc --noEmit`, `check:i18n` (442 keys), `check:contrast`, `build`, full Playwright suite (119 tests, with axe on the new panel) pass.

## Open
| Id | Finding | Severity | Plan |
|---|---|---|---|
| F4-a | The evaluation set uses a generated catalogue, not real data; it protects the rules, not the taste quality | Low | add a hand-labelled set from the pilot catalog in F9 |
| F4-b | Quiz mapping table (which notes stand for "sweet", "woody", ...) is a first proposal | Low | review with the owner or a perfumer before launch |
| F4-c | The estimated season and strength can exclude results when the source data is wrong | Low | shown as estimates; revisit when provenance scores exist |
| F4-d | The taste panel reloads vocabulary on every visit | Info | cache later if needed |

No Critical or High findings.
