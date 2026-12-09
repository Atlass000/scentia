// backend/functions/src/notifications/push.ts
import * as functions from 'firebase-functions/v2/https';
import * as scheduler from 'firebase-functions/v2/scheduler';
import * as logger from 'firebase-functions/logger';
import * as admin from 'firebase-admin';
import { z } from 'zod';
import { assertAdmin } from '../utils/admin';

interface ExpoPushMessage {
  to: string;
  title: string;
  body: string;
  data?: Record<string, unknown>;
  sound?: 'default';
  badge?: number;
  channelId?: string;
}

// ── EXPO PUSH SENDER ─────────────────────────────────────────
async function sendExpoPushNotifications(messages: ExpoPushMessage[]) {
  const chunks = [];
  for (let i = 0; i < messages.length; i += 100) {
    chunks.push(messages.slice(i, i + 100));
  }
  for (const chunk of chunks) {
    const res = await fetch('https://exp.host/--/api/v2/push/send', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify(chunk),
    });
    const data = await res.json() as any;
    logger.info('Expo push response:', JSON.stringify(data).slice(0, 200));
  }
}

const PAGE = 500;

/** Streams push tokens of opted-in users page by page (no silent cap). */
async function* pushTokenPages(extra?: (q: admin.firestore.Query) => admin.firestore.Query): AsyncGenerator<string[]> {
  let q: admin.firestore.Query = admin.firestore().collection('users')
    .where('pushEnabled', '==', true)
    .where('expoPushToken', '!=', null);
  if (extra) q = extra(q);
  q = q.orderBy('expoPushToken').limit(PAGE);
  let last: admin.firestore.QueryDocumentSnapshot | undefined;
  for (;;) {
    const snap = await (last ? q.startAfter(last) : q).get();
    if (snap.empty) return;
    yield snap.docs.map((d) => d.data().expoPushToken as string).filter(Boolean);
    if (snap.size < PAGE) return;
    last = snap.docs[snap.docs.length - 1];
  }
}

// ── WEEKLY RECOMMENDATION PUSH ────────────────────────────────
// Runs every Monday at 10:00 AM UTC
export const sendWeeklyRecommendations = scheduler.onSchedule(
  { schedule: 'every monday 10:00', timeZone: 'UTC', region: 'us-central1' },
  async () => {
    const WEEKLY_MESSAGES = [
      { title: 'Your weekly scent awaits ✦', body: 'New fragrance recommendations curated just for you.' },
      { title: 'A new discovery, every week.', body: 'Your Scentia picks for this week are ready.' },
      { title: 'What will you discover today?', body: 'Fresh fragrance matches are waiting in your Scentia.' },
      { title: 'The art of scent continues.', body: 'We have new recommendations tailored to your profile.' },
    ];
    const msg = WEEKLY_MESSAGES[new Date().getDate() % WEEKLY_MESSAGES.length];

    let sent = 0;
    for await (const tokens of pushTokenPages()) {
      const messages: ExpoPushMessage[] = tokens.map(token => ({
        to: token,
        title: msg.title,
        body: msg.body,
        sound: 'default',
        channelId: 'scentia-weekly',
        data: { type: 'weekly_recommendation', screen: 'finder' },
      }));
      await sendExpoPushNotifications(messages);
      sent += messages.length;
    }
    logger.info(`Weekly push sent to ${sent} users`);
  }
);

// ── RE-ENGAGEMENT PUSH (inactive 7 days) ─────────────────────
export const sendReEngagementPush = scheduler.onSchedule(
  { schedule: 'every wednesday 14:00', timeZone: 'UTC', region: 'us-central1' },
  async () => {
    const db = admin.firestore();
    const cutoff = new Date();
    cutoff.setDate(cutoff.getDate() - 7);

    const snap = await db.collection('users')
      .where('pushEnabled', '==', true)
      .where('expoPushToken', '!=', null)
      .where('lastActiveAt', '<', admin.firestore.Timestamp.fromDate(cutoff))
      .limit(200)
      .get();

    if (snap.empty) return;

    const messages: ExpoPushMessage[] = snap.docs
      .map(d => d.data().expoPushToken as string)
      .filter(Boolean)
      .map(token => ({
        to: token,
        title: 'Your signature scent is still out there.',
        body: 'Come back and let Scentia find it for you.',
        sound: 'default',
        data: { type: 're_engagement', screen: 'finder' },
      }));

    await sendExpoPushNotifications(messages);
    logger.info(`Re-engagement push sent to ${messages.length} users`);
  }
);

// ── MANUAL PUSH (admin callable) ─────────────────────────────
const ManualPushSchema = z.object({
  title: z.string().trim().min(1).max(100),
  body: z.string().trim().min(1).max(300),
  targetUids: z.array(z.string().min(1).max(128)).max(200).optional(),
});
export const sendManualPush = functions.onCall(
  { region: 'us-central1' },
  async (request) => {
    await assertAdmin(request.auth?.uid);
    const parsed = ManualPushSchema.safeParse(request.data);
    if (!parsed.success) throw new functions.HttpsError('invalid-argument', 'Invalid push');
    const { title, body, targetUids } = parsed.data;

    const tokens: string[] = [];
    if (targetUids && targetUids.length > 0) {
      const docs = await Promise.all(targetUids.map(uid => admin.firestore().doc(`users/${uid}`).get()));
      tokens.push(...docs.map(d => d.data()?.expoPushToken).filter(Boolean));
    } else {
      for await (const page of pushTokenPages()) tokens.push(...page);
    }

    const messages: ExpoPushMessage[] = tokens.map(token => ({
      to: token, title, body, sound: 'default',
    }));

    await sendExpoPushNotifications(messages);
    logger.info(`Manual push sent to ${messages.length} users`);
    return { sent: messages.length };
  }
);
