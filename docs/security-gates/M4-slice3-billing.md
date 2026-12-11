# Security gate report: M4 slice 3 (paid plans with Stripe, test mode only)

Date: 2026-12-10. Scope: module `Scentia.Billing` (subscriptions, Stripe gateway, webhook), `IPaidPlanSource` in Contracts, plan
lookup in Library, deletion and export changes, pricing page, account plan card. Method: `SECURITY_GATE.md`. Every attack below is an
automated test against our own code with a fake Stripe; nothing reached the network and no real payment exists.

Honest limit: written and run by the same team that built it; real Stripe test-mode behaviour (retries, event order, dashboard
settings) can only be checked once the owner has a Stripe test account (planned for M6), and an independent test is planned for M7.

## Findings

| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-B-a | Medium (money), Low today | A user who opens two checkout pages and pays in both would get two subscriptions at Stripe, because "already subscribed" is only known after the first webhook | **Fixed in M5 (2026-12-10).** (1) One open checkout per user: a per-user lock taken in a transaction (advisory lock) refuses a second payment page for 30 minutes unless the user came back from the first (`/billing/checkout/leave`) or Stripe failed. (2) If a second live subscription still arrives for a paying user, the webhook never lets it take over, cancels it at Stripe and logs it (refund of its first payment is still a manual or M6 step). Tests: parallel checkouts, leave, failure release, extra subscription. |
| RT-B-b | Low | Events created in the same second can be applied in either order (Stripe orders by second) | Accepted: the newest second wins; the paid state is re-sent by Stripe on every change. Revisit with real test-mode events in M6. |
| RT-B-c | Info | A late renewal webhook could flicker a paying user to Free | Mitigated: a one day grace after the period end (`PlanRules.PeriodGrace`); `past_due` itself is Free at once by owner decision. |

No Critical or High findings. The Medium item is open on purpose and blocks switching on live payments, not this merge.

## Attacks tried and held

- Webhook without header, wrong secret, tampered body, old timestamp (replay window): all 400, nothing changes (`BillingApiTests`, `WebhookSignatureTests`).
- Replay of a processed event, and an older event arriving after a newer one: ignored; the plan does not change back.
- Price tampering: the client sends only plan and interval; unknown plans or intervals, `price` fields, and Essential yearly are all 400; an event with a price that is not on our list gives no paid plan.
- Buying or managing for someone else: user id comes from the session; user B cannot open A's portal or see A's plan.
- Second checkout while paying: 409. Portal without a billing account: 409.
- Forged "paid" state from the browser: there is no endpoint that sets a plan; the plan changes only from a verified webhook.
- Webhook flood: cut off by the per-address rate limit (429); bodies over 64 KB get 413; garbage JSON is acknowledged and ignored; no secret configured means the webhook answers 503.
- Live key guard: the API refuses to start with `sk_live_` or `rk_live_` unless `Billing:AllowLive` is true (it is false and stays false until the owner approves).
- Stripe down: clean 503 for the user, details only in the log; bodies and keys are never logged.
- Downgrade: after past_due or cancel the user is Free again at once (limits apply to new searches and new favorites; saved favorites are kept).
- Account deletion: cancels the subscription at Stripe and removes the rows; another user's subscription is untouched; export lists the subscription.
- Architecture: Billing layers kept, the only new anonymous endpoint is the webhook (allow-listed and rate limited), Billing needs an eraser and exporter (it has both), modules still reference only Contracts.
- Web: pricing page (both languages) and the account page are axe-clean; no price text appears on the pricing page.

## Accepted or open

| Item | Severity | Revisit |
|---|---|---|
| RT-B-a (double checkout) | Medium for live payments | before any live payment (new gate) |
| Real Stripe test-mode run, webhook endpoint registration, Stripe account set-up by the owner | Info | M6 |
| Stripe Tax, invoices, refunds and receipts are not configured | Info | before launch (legal review) |
| Everything from slice 2 still open (proxy address, history clean-up job) | see slice 2 | M6 |

## Result

Gate passed for M4 slice 3 in test mode. Live payments stay off until RT-B-a is fixed, a new gate passes and the owner approves.
