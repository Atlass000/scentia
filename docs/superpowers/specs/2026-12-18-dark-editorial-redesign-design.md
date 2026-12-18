# Dark editorial redesign of the whole site

Status: proposal, waiting for owner approval. Date: 2026-12-18.
Owner request: "the whole website should look like this" (three reference screen recordings of tubik's "Niche Perfume Store Website" on layers.to; only stills were looked at, not the motion).

## What the reference shows (from stills)
Near-black ground. Full-bleed macro flower photography (deep blue dahlia, purple orchid, teal petals). A product bottle centred, with a line of text curved on a circle around it. Large display type mixing italic and upright serif ("Niche *Fragrance* Collection"). Tiny uppercase navigation and captions. A calm loading screen. Motion is scroll- and load-driven (not judged here).

## What we will not copy
The reference images, bottles, brand names (for example Byredo) and the text are somebody else's work. We take the mood only: palette, type, layout, motion style. Rule 3 of AGENTS.md also applies: no fabricated products or quotes shown as real.

## Proposal
1. Tokens (`globals.css`): dark theme becomes the default (`--color-surface` near black, ink warm white, one accent per page theme: indigo, violet, teal). The light tokens stay behind `prefers-color-scheme: light` only if the owner wants a light mode; default is dark only. `npm run check:contrast` keeps gating every pair (AA).
2. Type: self-hosted open-licence fonts through `next/font` (no request to Google at run time): a high-contrast display serif with true italics for headings (candidates: Cormorant Garamond, Playfair Display, both SIL OFL) and the existing sans for body text. Micro labels: small uppercase, wide tracking, never below 12 px and AA contrast.
3. Components (`components/ui`, header, footer, finder, catalog, fragrance page, account, pricing, admin): restyled through tokens and the kit, not page by page. Admin stays plain and dense (readability first), only recoloured.
4. Home page: hero with a full-bleed photo, a centred bottle drawn as an SVG, and a circular text ring (SVG `textPath`, rotating slowly). Fragrance and brand pages use the same ring around a generic bottle outline until real packshots exist (we have no rights to packshots).
5. Imagery (owner chose: free CC0 stock): a small set of flower photographs from Pexels or Unsplash (CC0 / free licence), each recorded with author and link in `docs/INTEGRATIONS.md`; resized and served as AVIF/WebP with `next/image`, hero under 150 KB. No photo of a real brand's bottle.
6. Motion: a short loading intro on first visit only, a slow ring rotation, gentle fade on scroll. All of it off under `prefers-reduced-motion` and none of it blocks content (LCP stays text or the hero image with a fixed size).
7. Quality gates that must still pass: axe (WCAG 2.2 AA), `check:contrast`, Lighthouse budgets (performance at least 0.9, accessibility 1, SEO 1, LCP at most 2.5 s), the nonce CSP (no inline styles added; images are same-origin), all existing e2e tests (text and roles unchanged, so tests keep working).

## Steps (each a PR, each with checks green)
1. Tokens, fonts, ui kit, header and footer.
2. Home hero, ring component, loading intro.
3. Finder, catalog, brand and fragrance pages.
4. Account, pricing, For you, auth pages, legal pages, admin recolour.
5. Gate report `docs/security-gates/` (CSP, performance, accessibility) and owner review of screenshots in both languages.

## Questions for the owner
1. Dark only, or keep a light mode too? (Proposal: dark only.)
2. One accent colour for the whole site, or the accent changes per page like the reference (indigo, violet, teal)? (Proposal: changes per page area.)
3. Fonts: Cormorant Garamond (more delicate) or Playfair Display (stronger)? (Proposal: Cormorant Garamond for headings.)
4. The session cannot reach Pexels or Unsplash unless the owner allows those hosts; otherwise the owner downloads about six photographs and sends them.

## Risks
Heavy photography can hurt Lighthouse performance: sizes are budgeted and measured. Dark pages with thin italic type can fail contrast: every token pair is checked. Motion can harm some users: reduced-motion is honoured.
