# Site design and accessibility audit (2026-12-20)

Scope: public pages home, finder, catalog (with sentence search), fragrance, rankings, register and a public collection, at 1440 and 390 px, on the main branch of 2026-12-20, with the mock API (so the catalog shows 8 sample fragrances, one rated). Method: screenshots, a script that measures overflow, text smaller than 12 px and tap targets smaller than 44 px, and a read of the pages against `docs/superpowers/specs/2026-12-18-dark-editorial-redesign-design.md`, `CLAUDE.md` and the plain-wording rules. Screenshots are in `docs/design-reviews/2026-12-20/` (after the fixes below; two "before" images show the overflow).

Scentia's own identity wins over any skill advice: dark editorial look, Bodoni Moda, no inline styles, 4.5:1 contrast, 44 px targets, reduced motion. Nothing below changes that identity. Not checked: motion, reduced-motion behaviour, signed-in pages, admin, Lighthouse scores (CI does those), real photography (none exists yet).

## P1: must fix before the pilot

| # | Page | What | Why | Fix | Status |
|---|---|---|---|---|---|
| 1 | Catalog, finder, sentence results (mobile) | The sentence box was a fixed 384 px wide, so these pages scrolled sideways on a 390 px phone (page 404 px wide) | Horizontal scroll on the main search pages | Wrapper `w-full max-w-96`, input `w-full` | **Fixed** |
| 2 | All pages (mobile) | Main navigation text was 11 px | The redesign spec says labels never go below 12 px | `max-md:text-xs` with tracking 0.06em (still wraps to two rows) | **Fixed** |
| 3 | Catalog, brands, rankings, collection, prices box, footer | Result and name links were 20 to 32 px tall; footer links were 41 px wide | Touch targets below the 44 px rule | `min-h-11` on those links, `min-w-11` on footer links | **Fixed** |
| 4 | Home | The hero says "Find perfumes by the notes you love. Coming soon." directly under the headline "Perfumes by the notes you love" | It repeats the headline, and "Coming soon" is wrong once the pilot is running | Needs the owner's wording (factual copy). Suggestion: "Pick the notes you love and see real perfumes that contain them. Free to try." and drop "Coming soon" | **Open, needs Atlas** |

## P2: should fix soon

| # | Page | What | Why | Fix | Status |
|---|---|---|---|---|---|
| 5 | Finder | The new sentence box sits above the main task (pick notes), so the first screen on a phone shows a second search before the finder | Two searches compete; the finder is the main action and the sentence box searches a different thing (the catalog) | Move the box under the note picker, or turn it into one link line ("Prefer to describe it? Search the catalog") | **Fixed** (finder now has one link line to the catalog sentence search; `e2e/ask-catalog.spec.ts`, `e2e/layout.spec.ts`) |
| 6 | Catalog (and any list) with little data | With 8 items the page is a plain list with a bare "8 fragrances"; no "why is it small" explanation | Looks unfinished to pilot users | One honest sentence under the count while the catalog is small: "The catalog is growing; we only list fragrances we can describe from open sources" (wording for the owner) | **Open, needs Atlas** (the sentence is factual wording about our sources) |
| 7 | Register (mobile and desktop) | Field labels are small uppercase ("NAME", "E-MAIL", "DATE OF BIRTH"), all other forms use sentence case; the legal links in the checkbox text are 17 px tall | Inconsistent forms; inline links are allowed by WCAG 2.2 but hard to tap | Use the same label style as the catalog form; give the two legal links `py-3` or move them to their own line | **Fixed** (form labels are sentence case, legal links have 44 px of height; `e2e/layout.spec.ts`) |
| 8 | Fragrance page (mobile) | Title block starts 47 px from the edge while the rest of the site starts at 20 px | Looks misaligned next to the header | Use the page gutter (`px-5`) for the scene text on small screens | **Fixed** (text columns use the page gutter; `e2e/layout.spec.ts`) |
| 9 | Fragrance page | The three actions on the right are one filled-outline button and two underlined text lines with the same weight as the caption | Hierarchy of actions is unclear | Keep one outlined primary action, style the other two as the same text link style used elsewhere | **Fixed** (the two anchors use the plain underlined link style) |
| 10 | Mobile navigation | "Plans" link is 43 px wide; the menu is two wrapped rows of links | Touch width 1 px under the rule; the second row holds one item only | `min-w-11` on header links; consider a menu button for narrow screens when more items arrive | **Fixed** (`min-w-11` on header links; `e2e/layout.spec.ts`). A menu button stays a later idea |

## P3: polish

- **Fixed:** footer container now uses the page gutters. (Was: footer container (max-w-5xl, 976 px) wider than the page container (880 px), so "© 2026 Scentia" does not line up with page text. Use the same container.)
- Home hero shows a small uppercase line "NICHE FRAGRANCE GUIDE" above the headline. It is part of the editorial identity, so it stays, but it adds nothing the headline does not say; consider dropping it (the impeccable skill bans such eyebrows; identity decides).
- Bottle drawing text is 6.5 to 8 px. It is decorative SVG art, but make sure it stays `aria-hidden` and is not announced.
- The rankings table has no header row semantics on small screens (rank, name, house, score are spans); fine for now, revisit when lists reach 20 rows.
- **Fixed:** the rankings date uses a long format (day, month name, year).
- Checkbox inputs are 20 px; their labels are larger, so the tap area is fine. Keep.

## What works well

Dark ground, Bodoni Moda display type and the circular text ring on the fragrance page carry the identity. Contrast checks pass (`npm run check:contrast`). Each page has one h1. No page overflows sideways after fix 1. Forms have visible labels and hints; the catalog and finder wording is plain.

## Checks run

`npm run lint`, `npx tsc --noEmit`, `npm run check:i18n`, `npm run check:contrast`, `npm run build`, and the same measuring script before and after (overflow 404 px to 390 px on three pages, 11 px nav text gone, list-link targets 44 px).
