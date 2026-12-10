# M3 design: design system, layouts, i18n, accessibility

Status: **approved by the owner with the decisions below** (2026-12-10).
Covers milestone M3 of `docs/superpowers/plans/2026-12-09-rebuild-roadmap.md`. Web only (`apps/web`).

## Goal

Replace the placeholder look with one consistent, accessible, bilingual (TR/EN) interface kit that every later
feature (finder, fragrance pages, favorites, plans, admin) is built from. No new business features in M3.

## Owner decisions (2026-12-10)

1. No logo yet and the site will be redesigned heavily later: **keep the current look**, build the *infrastructure* (tokens in one
   place, reusable components, i18n, accessibility) so a later redesign is a token and component change, not a rewrite.
   Visual-direction items below are therefore defaults, not a design commitment.
2. Default language **English**; the goal is **all major world languages**. The i18n layer must scale to many locales and to
   right-to-left scripts (Arabic, Hebrew, Persian) from day one. M3 ships English and Turkish; adding a language must be one JSON file.
3. A plain text wordmark "Scentia" is fine until a logo exists.
4. Legal pages are drafted by us, reviewed by a lawyer before launch.

## Visual direction (defaults, replaceable)

Fragrance is a sensory, premium topic, so the proposal is calm and editorial, not "techy":

- **Mood:** warm, quiet, lots of white space, large type, soft shapes.
- **Colour tokens** (Tailwind 4 `@theme`): warm neutral scale (stone, already in use), one deep accent
  (proposal: dark amber/bronze `#8a5a2b` family) for primary actions, plus success/warning/danger. All text/background
  pairs are checked for WCAG AA contrast (4.5:1 body, 3:1 large text and UI) by a script in CI.
- **Type:** the current system font stack stays for now (no font download, no CDN, fastest). Fonts are one token
  (`--font-sans`, `--font-display`), so a brand font can be added in the redesign without touching components.
- **Shape and motion:** 12 px radius, soft shadows, 150 ms transitions, all animation off under `prefers-reduced-motion`.
- **Dark mode:** deferred; tokens are CSS variables so it can be added later without rewriting components.

## Building blocks

| Group | Components |
|---|---|
| Foundation | design tokens, global styles, focus ring, visually-hidden helper, skip link |
| Form | Button, TextField, PasswordField (show/hide), Select, Checkbox, FormError, FormSuccess (replaces today's `AuthForm` styling) |
| Feedback | Alert, Toast (live region), Spinner, Skeleton |
| Layout | AppShell (header, footer, main), Container, Stack/Grid helpers, responsive navigation with a mobile menu |
| Content | Card, Badge (for notes and accords), Tag input shell (for the finder, no logic yet), Dialog (focus trap, Escape) |

Each component lives in `apps/web/components/ui`, is typed, has keyboard behaviour defined, and appears on an internal
`/design` page (not linked, `noindex`, disabled in production builds) that serves as the living style guide.

## Pages in M3

Restyled with the kit: home (landing), register, confirm e-mail, sign in, forgot/reset password, account.
New static shells (no data yet): finder (`/finder`), fragrance page layout (`/fragrance/[slug]` placeholder), legal pages
(privacy notice, terms, cookie notice; text drafted but marked "to be reviewed by a lawyer"), 404 and error pages.

## Internationalisation

- Decision: a small own i18n layer instead of a library (fewer dependencies, no Next 16 compatibility risk, full control of RTL).
  Language is chosen by cookie, then `Accept-Language`, then English. Path-based locales (`/tr/...`) with `hreflang` are added in M4
  together with the public fragrance pages, where SEO needs them.

- Locales: `en` (default) and `tr` in M3; any language is added by dropping a dictionary file and one line in the locale list.
  The visitor's `Accept-Language` picks the language, otherwise English; switchable in the header, remembered in a first-party
  cookie (no tracking). Layout uses logical CSS properties (`margin-inline-start`, `text-align: start`) and `dir` per locale so right-to-left works.
- Strings live in one JSON dictionary per language; no hard-coded text in components (a lint rule and a test check that both
  files have the same keys). Library: `next-intl` if it supports Next 16 cleanly, otherwise a small own provider (decided in the plan).
- Dates, numbers and plural forms through `Intl`.
- API error messages stay English for now; the web maps the known cases to translated text (later: error codes).

## Accessibility (WCAG 2.2 AA)

- Semantic HTML first, ARIA only where needed; every input has a label and an error tied with `aria-describedby`.
- Visible focus, logical tab order, no keyboard traps, minimum 24 px targets, `lang` attribute per page.
- Automated: `axe-core` through Playwright on every page and component state in CI (fails the build on violations);
  manual keyboard and screen-reader pass recorded in the milestone report.

## Security work that belongs here

- Replace CSP `'unsafe-inline'` for scripts with per-request nonces (closes the open item from the M2 gate).
- No third-party scripts, fonts or images; `img-src 'self' data:` stays.
- Forms keep the same-origin API proxy; no tokens in JS-readable storage.

## Out of scope

Real data on finder and fragrance pages (M4), payments UI (M4), admin UI (M4), native apps, dark mode, animations beyond
simple transitions, brand logo design (a simple wordmark is used until the owner supplies a logo).

## Done when

1. All pages above use the kit; no page uses ad-hoc colours or font sizes.
2. `/design` shows every component in every state.
3. Axe finds no violations; contrast script passes; Lighthouse accessibility ≥ 95 and performance ≥ 90 on the home page.
4. TR and EN complete, switch works, key-parity test passes.
5. CSP has no `'unsafe-inline'` for scripts; M3 Red/Blue gate passed and reported.
6. The owner has seen the running pages (screenshots in the report) and approved.

## Questions for the owner (answered, see decisions above)

1. Is the warm, editorial direction with a bronze accent right, or do you prefer another mood (cooler and modern, dark and luxurious, colourful)? Any brand colours or a logo already?
2. Default language for visitors without a preference: Turkish or English?
3. Is a simple text wordmark "Scentia" acceptable until a logo exists?
4. Legal pages: we only draft them; a lawyer should review before launch. OK?
