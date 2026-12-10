# M4 slice 3 design: paid plans with Stripe (test mode only)

Status: proposed, waiting for the owner. Follows `2026-12-10-m4-slice2-library-design.md` (merged). Requirements: PRD F-07, F-08.

## Scope

In: Essential and Premium plans, Stripe Checkout to buy one, Stripe Customer Portal to change or cancel, a webhook that keeps the
plan in sync, the plan shown on the account page and used by the search and favorites limits, cancel-on-account-delete.
Out: live payments (never switched on without the owner's explicit approval), invoices/tax set-up, referrals (slice 4),
admin overview (slice 5), store billing (web only, ADR-009).

## Plans (ADR-008, unchanged unless the owner changes them)

| Plan | Searches | Favorites |
|---|---|---|
| Free | 3/day, 15/month | 5 |
| Essential | 10/day, 100/month | unlimited |
| Premium | 100/day, no monthly cap | unlimited |

Prices are not stored by us: Stripe holds the price objects, we only keep an allow-list of price ids in configuration
(`Billing:Prices:Essential`, `Billing:Prices:PremiumMonthly`, `Billing:Prices:PremiumYearly`). A price id not on the list is refused.

## Module `Scentia.Billing` (schema `billing`)

- Layers as the other modules; references only `Scentia.Contracts`. Implements `IUserPlan` (replaces the Free fallback via DI),
  `IUserDataEraser` and `IUserDataExporter`.
- Contracts change: `PlanLimits` gains the Essential and Premium rows; Library reads limits from `IUserPlan` already, so it needs no
  code change except new limit values (unlimited = null).
- Tables: `subscriptions` (`user_id` unique, `plan_code`, `status`, `current_period_end`, `stripe_customer_id`,
  `stripe_subscription_id`, `cancel_at_period_end`), `stripe_events` (`event_id` pk, `type`, `processed_at`) for idempotency.
- Plan rule (ported from the old `plans.ts`, with its tests): active, trialing and past_due keep the paid plan until the period
  ends; anything else is Free. An expired or missing row means Free.

## Endpoints

- `POST /api/v1/billing/checkout` (signed in, rate limited): body `{ plan, interval }` mapped server-side to an allow-listed price;
  creates a Checkout session with `client_reference_id` = our user id, returns the Stripe URL. Refuses when the user already has a
  paid subscription (use the portal instead).
- `POST /api/v1/billing/portal` (signed in): creates a Customer Portal session for the stored customer id.
- `GET /api/v1/me/subscription` (signed in): plan, status, renewal or end date.
- `POST /api/v1/billing/webhook` (anonymous by design, **not** cookie based): verifies the Stripe signature over the raw body
  with a tolerance of 5 minutes, rejects replays by event id, handles `checkout.session.completed`,
  `customer.subscription.created|updated|deleted`, `invoice.payment_failed`. Unknown events are acknowledged and ignored.
  The user is found from our stored customer id or `client_reference_id`, never from client-supplied data.
- All redirect URLs are built on the server from the configured web origin.

## Safety rules

- The plan changes only from a verified webhook. The browser returning from Checkout shows "processing" until the webhook arrives.
- Stripe secret key and webhook secret are only configuration secrets (environment, never the repo). Test keys only: the API refuses
  to start in Production if the key starts with `sk_live_` unless `Billing:AllowLive=true`, which stays false until the owner approves.
- Stripe is called through a small `IStripeGateway` port, so tests use a fake and never reach the network.
- Account deletion cancels the Stripe subscription (best effort, logged) and removes our rows; the export includes the rows.
- The webhook endpoint is exempt from the cookie/CSRF rules but has its own rate limit and a 64 KB body cap.

## Web

`/account` gets a plan card (current plan, renewal date, "Change plan" and "Manage billing"), a `/{en,tr}/pricing` page that
lists the three plans (limits only, no invented prices; the price shown comes from Stripe when configured), and a checkout result
page. Texts in en and tr. Mock API for e2e gets the new endpoints.

## Tests and gate

- Unit: plan rules, price allow-list, signature check (valid, wrong secret, old timestamp, tampered body), idempotency.
- API: webhook flows with the fake gateway, plan changes the limits seen by search and favorites, delete account cancels,
  export contains the rows, architecture tests (Billing layers, eraser and exporter present, webhook is the only anonymous
  billing endpoint).
- Red/Blue: forged and replayed webhooks, price tampering, buying for another user, double subscription, live-key guard,
  limit bypass after downgrade, webhook flooding. Report `docs/security-gates/M4-slice3-billing.md`.

## What the owner has to do (only for a real test run, not needed to merge)

Create a free Stripe account, stay in **Test mode**, create the products and prices, and put the keys into the hosting
configuration when we reach M6. Nothing is paid and no card is needed for test mode.

## Questions for the owner

1. Keep the three plans and limits above (Free, Essential, Premium monthly + yearly)?
2. Is "Premium 100/day, no monthly cap" fine, or do you want one paid plan only at launch?
3. OK to build and test everything with a fake Stripe now, and try the real Stripe test mode later at M6?
4. Past-due payments keep the paid plan until the period ends (Stripe retries); OK?
