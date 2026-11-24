// backend/functions/src/payments/stripe.ts
import * as functions from 'firebase-functions/v2/https';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';
import Stripe from 'stripe';
import { z } from 'zod';
import { isAllowedPrice, loadPriceConfig, planForPrice, planForSubscriptionStatus } from './plans';

function getStripe() {
  return new Stripe(process.env.STRIPE_SECRET_KEY!, { apiVersion: '2024-04-10' });
}

const OPTS = { region: 'us-central1' as const, secrets: ['STRIPE_SECRET_KEY', 'STRIPE_WEBHOOK_SECRET'] };
const CreateSchema = z.object({ priceId: z.string().min(1).max(100) });

export const createSubscription = functions.onCall(OPTS, async (request) => {
  if (!request.auth) throw new functions.HttpsError('unauthenticated', 'Must be signed in');
  const parsed = CreateSchema.safeParse(request.data);
  // Only our own three prices may be bought: a client must not be able to pass
  // any other price id (for example a cheaper one) from the same Stripe account.
  if (!parsed.success || !isAllowedPrice(parsed.data.priceId, loadPriceConfig())) {
    throw new functions.HttpsError('invalid-argument', 'Unknown plan');
  }
  const { priceId } = parsed.data;
  const stripe = getStripe();
  const uid = request.auth.uid;
  try {
    const userRef = admin.firestore().doc(`users/${uid}`);
    const userData = (await userRef.get()).data();
    let customerId = userData?.stripeCustomerId;
    if (!customerId) {
      const customer = await stripe.customers.create({ email: request.auth.token.email, metadata: { uid } });
      customerId = customer.id;
      await userRef.update({ stripeCustomerId: customerId });
    }
    const subscription = await stripe.subscriptions.create({
      customer: customerId,
      items: [{ price: priceId }],
      payment_behavior: 'default_incomplete',
      payment_settings: { save_default_payment_method: 'on_subscription' },
      expand: ['latest_invoice.payment_intent'],
      metadata: { uid, priceId },
    });
    const invoice = subscription.latest_invoice as Stripe.Invoice;
    const paymentIntent = invoice.payment_intent as Stripe.PaymentIntent;
    return { subscriptionId: subscription.id, clientSecret: paymentIntent.client_secret };
  } catch (err) {
    logger.error('createSubscription:', err);
    throw new functions.HttpsError('internal', 'Subscription creation failed');
  }
});

// Cancels the caller's own subscription. The subscription id is read from the
// caller's user document, never taken from the request, so nobody can cancel
// someone else's subscription.
export const cancelSubscription = functions.onCall(OPTS, async (request) => {
  if (!request.auth) throw new functions.HttpsError('unauthenticated', 'Must be signed in');
  const userRef = admin.firestore().doc(`users/${request.auth.uid}`);
  const subscriptionId: string | undefined = (await userRef.get()).data()?.stripeSubscriptionId;
  if (!subscriptionId) throw new functions.HttpsError('failed-precondition', 'No active subscription');
  try {
    await getStripe().subscriptions.cancel(subscriptionId);
    await userRef.update({ subscription: 'free', stripeSubscriptionId: admin.firestore.FieldValue.delete() });
    return { success: true };
  } catch (err) {
    logger.error('cancelSubscription:', err);
    throw new functions.HttpsError('internal', 'Cancellation failed');
  }
});

export const getSubscriptionStatus = functions.onCall(OPTS, async (request) => {
  if (!request.auth) throw new functions.HttpsError('unauthenticated', 'Must be signed in');
  const data = (await admin.firestore().doc(`users/${request.auth.uid}`).get()).data();
  return {
    active: ['essential', 'premium'].includes(data?.subscription),
    plan: data?.subscription || 'free',
    expiresAt: data?.subscriptionExpiresAt?.toMillis?.() || null,
  };
});

/** Writes the plan implied by a Stripe subscription onto its user's document. */
async function syncSubscription(sub: Stripe.Subscription): Promise<void> {
  const uid = sub.metadata?.uid;
  if (!uid) {
    logger.warn(`stripeWebhook: subscription ${sub.id} has no uid metadata`);
    return;
  }
  const priceId = sub.items.data[0]?.price.id || '';
  const plan = planForSubscriptionStatus(sub.status, planForPrice(priceId, loadPriceConfig()));
  const update: Record<string, unknown> = {
    subscription: plan,
    subscriptionExpiresAt: admin.firestore.Timestamp.fromMillis(sub.current_period_end * 1000),
  };
  update.stripeSubscriptionId = plan === 'free' ? admin.firestore.FieldValue.delete() : sub.id;
  await admin.firestore().doc(`users/${uid}`).update(update);
}

export const stripeWebhook = functions.onRequest({ ...OPTS, invoker: 'public' }, async (req, res) => {
  const stripe = getStripe();
  let event: Stripe.Event;
  try {
    event = stripe.webhooks.constructEvent(req.rawBody, req.headers['stripe-signature']!, process.env.STRIPE_WEBHOOK_SECRET!);
  } catch {
    res.status(400).send('Signature failed');
    return;
  }

  // Stripe can deliver the same event more than once: process each id only once.
  const eventRef = admin.firestore().doc(`stripeEvents/${event.id}`);
  if ((await eventRef.get()).exists) {
    res.json({ received: true, duplicate: true });
    return;
  }

  try {
    switch (event.type) {
      case 'invoice.payment_succeeded': {
        const invoice = event.data.object as Stripe.Invoice;
        if (invoice.subscription) {
          await syncSubscription(await stripe.subscriptions.retrieve(invoice.subscription as string));
        }
        break;
      }
      case 'customer.subscription.updated':
      case 'customer.subscription.deleted':
        await syncSubscription(event.data.object as Stripe.Subscription);
        break;
      default:
        break;
    }
    await eventRef.set({ type: event.type, processedAt: admin.firestore.FieldValue.serverTimestamp() });
    res.json({ received: true });
  } catch (err) {
    logger.error(`stripeWebhook ${event.type} ${event.id}:`, err);
    res.status(500).send('Processing failed'); // Stripe will retry
  }
});
