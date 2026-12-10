# M4 slice 4 design: referrals (invite a friend, both get Premium days)

Status: approved by the owner 2026-12-10 (old rules kept, rewards stack with paid plans as Premium while they run, inviter cap 360 days, rewards are given after the new user's first search). Follows `2026-12-10-m4-slice3-subscription-design.md` (merged). Requirements: PRD F-09.

## Scope

In: every signed-in user has a personal invite code; a new user redeems a friend's code once; both get 30 days of Premium.
Out: paid rewards, leaderboards, e-mail invitations (we never send mail to addresses a user types in), admin overview (slice 5).

## Rules (ported from the Firebase version, `referrals/eligibility.ts`, with its tests as the specification)

- A code is 8 characters from an unambiguous alphabet (no 0/O/1/I/L), random from a cryptographic generator, created the first time the owner asks.
- Redeeming fails, with distinct reasons, when: code unknown, it is your own code, you already redeemed one, your account is older than 7 days, the code has reached 50 uses.
- A successful redeem is first *pending*. When the redeemer completes their first search after redeeming, both sides get `reward_days` (30) of Premium, added to whichever is later: now or their current grant end. The inviter earns at most 360 days in total (`reward_days_earned` on the code); the new user always gets their 30.
- One redemption per account, ever (unique on the redeemer). The use counter of a code never goes down, even if an account is deleted.

## Module `Scentia.Referrals` (schema `referrals`)

- References only `Scentia.Contracts`. Tables: `codes` (`user_id` pk, `code` unique, `uses`, `reward_days_earned`, `created_at`), `redemptions` (`redeemer_id` pk,
  `code_user_id`, `redeemed_at`, `rewarded_at` null while pending), `grants` (`user_id` pk, `plan_code` "premium", `ends_at`).
- Contracts additions: `ISearchCompletedListener` (Library calls every listener after a successful signed-in search, failures never break the search; Referrals implements it to pay out pending rewards), `IPlanGrantSource` (Referrals implements: "which plan does a grant give this user right now, or none") and
  `IAccountAge` (Identity implements: when was the account created). Billing's plan lookup takes the better of its Stripe plan and the grant,
  so a paying Essential user is Premium while a grant runs and falls back to Essential afterwards. Nothing is ever charged or refunded by a grant.
- Redeem is one transaction with a per-code advisory lock, so 100 parallel redeems of a code with 1 slot left give exactly 1.
- Implements `IUserDataEraser` and `IUserDataExporter` (code, redemption, grant).

## Endpoints (all signed in, rate limit "me" plus a stricter "redeem" limit of 5 a minute per address)

- `GET /api/v1/me/referral`: your code (created on first call), uses, max uses, reward days, whether you redeemed, grant end if any.
- `POST /api/v1/me/referral/redeem` `{ code }`: 200 with the new grant end, or 400/404/409 with a reason. Codes are normalised (case, spaces)
  and validated against the alphabet before any database lookup; the response for "unknown" and "wrong format" is the same.

## Web

Account page gets an "Invite friends" card (your code, a copy-able link `/register?ref=CODE`, uses so far) and, for accounts younger
than 7 days that have not redeemed, a small "I have a code" box. The register page keeps `?ref=` in the browser (local storage) so the box is
prefilled after the first sign-in. The plan card shows "Premium until <date> (invite reward)". Texts in en and tr.

## Abuse and privacy

- Farming with many fake accounts: confirmed e-mail is already required, the 7 day window, 50 uses a code, rate limit, and an optional cap
  on what one person can earn as inviter (question 3). Redemptions are written to the audit log with the time only (no address stored).
- A code reveals nothing about its owner; the redeem answer never says who invited you.
- Deleting an account removes its code, grant and redemption (other people's grants stay; the use counter stays).

## Tests and gate

Unit: eligibility rules and day arithmetic (ported tests), code format. API: happy path both sides, every rejection, parallel redeems
at the last slot, grant raises the plan limits then expires, paying user gets the better plan, delete and export, IDOR, rate limit,
architecture tests. Red/Blue report `docs/security-gates/M4-slice4-referrals.md`.
