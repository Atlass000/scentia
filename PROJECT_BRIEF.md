# Scentia — Project brief

> One page that says what Scentia is, who it is for and what it is not.
> Merges PRODUCT, SCOPE and PERSONAS. Owner: Atlas (@Atlass000). Last updated: 2026-11-25.

## What it is

Scentia is a fragrance finder for iOS, Android and the web. You pick the notes and the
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
- Accounts: email link, Google, Apple, Facebook sign-in; "my collection" shelf; favorites
- Multiple languages (Turkish and English first)
- iOS, Android and web from one Expo codebase; admin panel for the team

**Out (for now):**
- Selling perfumes ourselves, checkout of physical goods
- Phone-number / SMS sign-in (costs money per SMS; replaced by email links)
- Live price comparison (no free, reliable price source exists)
- Social features beyond reviews (follows, feeds, messaging)

## Anti-goals

Scentia fails, even if it works technically, if it:
- shows reviews, ratings or prices that real people or stores did not produce;
- recommends perfumes that do not exist;
- uses data it has no right to use (e.g. scraping Fragrantica, whose terms forbid it);
- lets users obtain paid features without paying.

## Constraints

- **No money for data.** Catalog data must come from free sources whose terms allow our use
  (see `docs/DECISIONS.md` ADR-002). Unavoidable costs: Apple developer ($99/yr),
  Google Play ($25 once), and any paid API we explicitly choose later.
- **Solo developer + AI agents.** Docs and code must stay small enough for one person to keep
  current. See `AGENTS.md`.
- **Firebase free tier first.** Architecture should run inside the Spark/Blaze free quotas at launch.
- **Legal:** KVKK (Turkey) and GDPR (EU users); App Store and Google Play review guidelines.

## Roadmap

| Phase | Goal |
|---|---|
| 1 · Cleanup & security | Close the holes, remove fabricated content, tests + CI, core docs |
| 2 · Fragrance database | Collect from free sources into our own Firestore catalog, weekly refresh |
| 3 · Recommendation engine | Note/accord similarity over the real catalog (no paid AI per search) |
| 4 · Accounts & profile | Email-link sign-in, Facebook, "my collection" shelf, App Check |
| 5 · Community & stores | Real user ratings/reviews, per-country store links, affiliate |
| 6 · Languages & web | More languages, Expo web on Firebase Hosting, public SEO pages |
| 7 · Launch | Privacy & account deletion, observability, store submission |

## Open questions

- Which countries and languages launch first? (assumption: Turkey + global English)
- Does a paid plan stay? If yes, App Store / Google Play billing rules apply (see ADR-009).
