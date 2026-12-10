# Security gate report: M4 slice 4 (referrals)

Date: 2026-12-10. Scope: module `Scentia.Referrals`, the new Contracts (`IPlanGrantSource`, `IAccountAge`, `ISearchCompletedListener`), the plan lookup in
Billing, the search hook in Library, the account page invite card and the register link capture. Method: `SECURITY_GATE.md`. Every attack below is an
automated test against our own code.

Honest limit: written and run by the same team that built it; an independent test is planned for M7.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-R-a | Medium (abuse, no data risk) | Someone can register many accounts (each needs a confirmed e-mail address) and let them redeem one code. The inviter is capped at 360 days, but every fake account still gets 30 days of Premium after one search | **Accepted for now, revisit in M5/M6.** Limits today: confirmed e-mail, 7 day window, 50 uses per code, per-address rate limits, source budget of 30 outside calls a minute for everyone. Options later: block disposable e-mail domains, a human check on sign-up, lower Premium reward for new accounts. The owner can also set `Referrals:RewardDays` to 0 at any time to switch rewards off. |
| RT-R-b | Low | The first version of the exporter would have created a code just by exporting data | **Fixed before merge** (reading no longer creates anything; a test exports a user who never opened the card). |

No Critical or High findings.

## Attacks tried and held

- Guessing codes: malformed (`' OR 1=1 --`, wrong length, forbidden letters) and unknown codes give the same 404; after 5 tries a minute the address gets 429.
- Own code, second redemption, second code, account older than 7 days, exhausted code: each rejected with its own status and nothing granted.
- Race for the last slot: 8 parallel redeemers, exactly one wins; the use counter is exact.
- Race for the payout: 8 parallel first searches pay the reward exactly once; the grant is 30 days, not 240.
- Inviter cap: with a cap of 60 days the third friend still gets their own 30 days but the inviter earns nothing more.
- Plans: a grant gives Premium, an expired grant falls back to the plan underneath, and a grant never lowers a paid plan (Billing takes the better one).
- IDOR: the user id always comes from the session; nobody can read or redeem for someone else; answers carry no other person's id and are `no-store`.
- Deletion: removes the person's code, grant and redemption, clears the link on other people's rows and leaves their rewards; export lists the data without creating any.
- Architecture: Referrals layers kept, modules reference only Contracts, the module has an eraser and an exporter, both new endpoints are signed-in only and rate limited.
- Web: the invite card is axe-clean in both languages; invite links keep only code-shaped values (`<script>` is dropped); the code is shown as text.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| RT-R-a (account farming) | Medium | M5/M6 |
| A search listener failure is logged and ignored so it can never break a search; a failed payout is retried on the user's next search | Info | none |
| Everything from slices 2 and 3 still open (proxy address, history clean-up, double checkout before live payments) | see those reports | M6 / before live payments |

## Result

Gate passed for M4 slice 4.
