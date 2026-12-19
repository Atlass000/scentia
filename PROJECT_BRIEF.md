# Scentia — Project brief

> One page that says what Scentia is, who it is for and what it is not.
> Merges PRODUCT, SCOPE and PERSONAS. Owner: Atlas (@Atlass000). Last updated: 2026-12-20.

## What it is

Scentia is a fragrance finder for the web (native apps may follow later, ADR-013). You pick the notes and the
character you like (fresh, sweet, woody…), and Scentia recommends real perfumes that match.
For each perfume you see its notes and accords, how long it lasts, what the community thinks
of it, and where to buy it in your country.

## Why

Choosing a perfume online is hard: descriptions are marketing, reviews are scattered, and the
stores that sell it differ by country. Scentia turns "I like rose and oud but nothing too
sweet" into a short list of real bottles you can go and buy.

## Who it is for

| Persona | Need | What success looks like |
|---|---|---|
| **The explorer** — knows a few perfumes they love, wants more like them | "Show me things that smell like what I already like" | Finds 2–3 new perfumes worth sampling in one session |
| **The gift buyer** — not an expert, buying for someone else | Plain-language guidance, where to buy, rough price | Leaves with one perfume and a store link |
| **The collector** — owns many bottles, follows releases | A shelf of their own collection, new releases, honest community opinion | Keeps their collection in the app and comes back weekly |

## Scope

**In:**
- Note/accord-based recommendations from a real fragrance catalog
- Fragrance pages: notes pyramid, accords, longevity, community ratings and reviews
- Store links per country (affiliate where available)
- Accounts: e-mail and password with two-step sign-in; favorites, history, taste profile, collections (social sign-in and passkeys are not built)
- Turkish and English now; Arabic next (ADR-024); Turkey first (ADR-022)
- Web app (Next.js) with an API (ASP.NET Core) and an admin area for the team; no native app yet

**Out (for now):**
- Selling perfumes ourselves, checkout of physical goods
- Phone-number / SMS sign-in (costs money per SMS, ADR-005)
- Price comparison from scraped data. Prices come only from permitted seller feeds or admin entry and are never shown stale as current (F7)
- Social features beyond reviews (follows, feeds, messaging)

## Anti-goals

Scentia fails, even if it works technically, if it:
- shows reviews, ratings or prices that real people or stores did not produce;
- recommends perfumes that do not exist;
- uses data it has no right to use (e.g. scraping Fragrantica, whose terms forbid it);
- lets users obtain paid features without paying.

## Constraints

- **No money for data.** Catalog data must come from free sources whose terms allow our use
  (see `docs/DECISIONS.md` ADR-002). There is no app-store fee while the product is web only; any paid API or service needs the owner's approval first.
- **Solo developer + AI agents.** Docs and code must stay small enough for one person to keep
  current. See `AGENTS.md`.
- **Free tiers first.** No paid service and no live payment without the owner's written OK (ADR-017, `AGENTS.md` rule 6). Production target: an Oracle Cloud Always Free VM with Docker and Caddy (`docs/RUNBOOK.md`); Stripe stays in test mode until approved.
- **Legal:** KVKK (Turkey) and GDPR (EU users).

## Roadmap

The rebuild milestones M1 to M7 (new stack, security gates, infrastructure, audit and pilot) are in `docs/superpowers/plans/2026-12-09-rebuild-roadmap.md`.
The 2027 product phases F1 to F9 (decisions, data model v2, public catalog, taste profile, community, rankings, sellers and prices, natural-language search,
pilot and launch) are listed in `CLAUDE.md`, each with a design in `docs/superpowers/specs/` and a gate report in `docs/security-gates/`.
F1 to F8 are built; F9 (closed pilot of 30 to 50 invited people, then go or no-go) waits for the server, domain, e-mail provider and legal review.
The old seven-phase Firebase roadmap that stood here is obsolete.

## Open questions

- Production hosting, domain and e-mail provider accounts (owner opens them shortly before the F9 pilot).
- Legal review of the privacy and terms texts, user content and price display before launch.
- Which Turkish shops allow price feeds (F7); until one does, the pilot runs without live prices.
- Does a paid plan stay? Stripe Checkout on the web is the chosen path (ADR-018); the payment provider for Turkey is still open.
