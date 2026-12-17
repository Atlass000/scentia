# Design: payment provider abstraction

Status: approach chosen by the owner on 2026-12-17 ("write the abstraction, Stripe stays"). No new paid service.

## Why
Stripe does not officially support businesses registered in Turkey (not on Stripe's country list; confirm with Stripe before launch). Which provider is used depends on the legal entity that sells, which is not decided. Billing code must not depend on one provider.

## What changes (code only, no schema change)
- `IStripeGateway` becomes `IPaymentGateway`, `StripeException` becomes `PaymentException` (checkout URL, portal URL, cancel subscription).
- New `IPaymentProvider`: name, signature header, whether the webhook is configured, and `ReadWebhook(payload, signature, now)` that verifies the signature and returns a neutral `PaymentEvent` (id, type, time, `SubscriptionUpdate`).
- `StripePaymentProvider` holds everything Stripe-specific (signature check, event JSON parsing). `WebhookProcessor` is provider-neutral (idempotency, ordering, double-subscription guard).
- `POST /api/v1/billing/webhook` is unchanged for Stripe. A second provider reuses the endpoint through its own `IPaymentProvider`.
- Config `Billing:Provider` (default `stripe`); an unknown value stops the API at start-up.

## Not done now (comes with the second provider)
- Column and table names still say Stripe (`StripeCustomerId`, `stripe_events`). The rename plus a `provider` column is one small migration, done together with the second provider (no live users, so no data risk).
- Provider-specific outbound client and host allow-list (like `IsStripeHttpsUrl`) for the new provider.
- Checks to run before choosing: foreign cards and currencies, subscription API, webhooks, sandbox, fees, contract terms.

## Security
Unchanged guarantees: signed webhooks, replay window, idempotent event ids, single open checkout, redirect-host allow-list, live keys refused. Existing billing tests pass unchanged apart from the renames.
