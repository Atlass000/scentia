# Glossary

Words used in the code and docs, plus how the note vocabulary works.

| Term | Meaning |
|---|---|
| **Note** | One smell named in a perfume's composition (rose, oud, vanilla). In code, a note **id** from `notes.json` (`rose`, `tonka-bean`). |
| **Note family** | Group of related notes (floral, woody, citrus, oriental, fresh, gourmand, fougère, chypre). Used for partial matches in ranking. |
| **Note pyramid** | Notes by evaporation stage: **top** (first minutes), **heart** (middle), **base** (dry-down). `untiered` = a source lists notes without stages. |
| **Accord** | A blended impression (e.g. "warm spicy") formed by several notes; some sources give a strength. |
| **Concentration** | EDT, EDP, Extrait… — how much perfume oil. |
| **Niche / designer** | Niche = specialised perfume houses; designer = fashion brands. Optional `category`. |
| **House** | The brand that sells the perfume. Canonicalized (`MFK` → `Maison Francis Kurkdjian`). |
| **Catalog record** | One fragrance in our `catalog` collection, merged from one or more sources. |
| **Source** | Where catalog data came from: `scento`, `perfumepicks`, `submission`, `admin`. |
| **Enrichment** | Asking sources during a search when our catalog has too few matches. |
| **Submission** | A user's "missing fragrance" suggestion, reviewed by an admin. |
| **Legacy favorite** | A favorite saved by the old AI version: not a catalog record. |
| **Contract test** | A test that calls a real external service to check its answers still match our adapter. |

## The note vocabulary (`notes.json`)

- **One file:** `apps/api/src/Scentia.Catalog/Application/notes.json` is the source. The API serves it through `GET /api/v1/notes`,
  so the web app has no copy to keep in sync.
- Each note: `id` (stable, never renamed), `family`, `en`, `tr`, `aliases` (lowercase spellings
  sources use: "agarwood", "orris root").
- `NoteVocabulary.IdFor()` matches English names, Turkish names, ids and aliases; it also understands
  "X notes", "X accord", plurals and "Agarwood (Oud)". Unknown names are **not** guessed: they
  go to `UnmappedNotes` on the catalog record.
- **Growing it:** add the most frequent unmapped names (new note or alias), keep ids lowercase-hyphenated,
  add TR and EN names, then run `dotnet test`.

## Estimated values (recommendation engine)
Shown to visitors as estimates, never stored, never presented as facts. Missing data gives "unknown", not a guess.

| Value | Rule |
|---|---|
| Intensity | From the concentration a source gave: cologne = light; eau de toilette = moderate; eau de parfum, parfum, extrait = strong. Anything else = unknown. |
| Season | Families that make up at least 30 % of the notes (the only family when there are three notes or fewer): citrus and fresh = spring, summer; floral = spring; woody, chypre, fougere = autumn; oriental and gourmand = autumn, winter. No notes = unknown. |
| Accord family | An accord name is mapped to a note family by keyword (for example "white floral" = floral, "warm spicy" = oriental). Unknown accords are ignored. |
| Tier weight | An exact note counts 3 points times: top 0.8, heart 1.0, base 1.0, untiered 0.9. Another note of the same family counts 1 point. Accords add up to 10 %. |

## Easy-mode quiz (F4)

Five questions, fixed answers, no free text; the answers become a suggested taste profile that the user reviews and saves (saving needs a paid plan). Code: `TasteQuiz` in `Scentia.Library`.

| Question | Answers | Effect |
|---|---|---|
| 1 When will you wear it? | daily, evening, special | Adds one family as a hint: daily = fresh, evening = oriental, special = chypre (never a family the user dislikes) |
| 2 Which season? | spring, summer, autumn, winter, any | Season preference (any = none) |
| 3 Scents you like (up to 3) | fresh, sweet, woody, floral, spicy | Liked families and notes of the group (table below) |
| 4 Scents you dislike (up to 3, or none) | same groups | Avoided notes (table below); a dislike removes the matching likes |
| 5 How strong? | light, moderate, strong | Strength preference |

| Group | Liked families | Liked notes | Avoided notes when disliked |
|---|---|---|---|
| fresh | fresh, citrus | bergamot, aquatic, green tea | aquatic, ozonic |
| sweet | gourmand, oriental | vanilla, tonka bean, caramel | vanilla, caramel, tonka bean |
| woody | woody | sandalwood, cedarwood, vetiver | oud, patchouli |
| floral | floral | rose, jasmine, peony | tuberose, rose |
| spicy | oriental | cardamom, pepper, cinnamon | pepper, cinnamon |
