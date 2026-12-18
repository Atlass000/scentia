# Redesign M3: verification of the whole system

Date: 2026-12-19. Scope: the dark editorial redesign (pilot, M2 and flower pictures) on `main` plus the flower-picture PR.

## What was checked
- 20 routes x 3 sizes (390x844, 768x1024, 1440x900), anonymous and signed in (user, admin): no horizontal overflow, exactly one `h1` per page, no console errors except the expected 401 of `/api/v1/me/*` when signed out and the 404 page's own 404.
- All 120 Playwright e2e tests (axe WCAG A/AA, CSP, sign-up with 18+ and terms, sign-in, two-step sign-in, pricing/renewal terms, referral, favourites, admin) pass.
- Contrast script: no failing pair. Lighthouse (catalog, brand, fragrance): accessibility 1, SEO 1, performance 0.95-0.99, no assertion failure.

## Findings and fixes
| # | Finding | Fix |
|---|---|---|
| 1 | Fragrance page logged two CSP violations: `next/image` adds an inline `style` | Plain `<img>` for the flower pictures |
| 2 | `/favicon.ico` returned 404 on every first visit | Added `app/icon.svg` (placeholder until the logo exists) |

## Open
- Fragrance-page LCP is about 2.5 s, right at the 2.5 s budget. First place to look if CI turns red.
- The flower pictures are AI-generated illustrations (see `docs/INTEGRATIONS.md`); the owner must confirm commercial-use terms before launch. The page labels them as illustration.
- Real photographs would raise the quality; the pictures are mostly upscaled from about 313 px sources.
