// backend/functions/src/index.ts
import * as admin from 'firebase-admin';
admin.initializeApp();

export { searchFragrances, refreshCatalog, reviewSubmission } from './catalog/functions';
export { createSubscription, cancelSubscription, getSubscriptionStatus, stripeWebhook } from './payments/stripe';
export { onUserDeleted } from './users/cleanup';
export { onNewFavorite, onFavoriteRemoved } from './users/triggers';
export { applyReferralCode } from './referrals/applyReferralCode';
export { getMyReferral } from './referrals/getMyReferral';
export { sendWeeklyRecommendations, sendReEngagementPush, sendManualPush } from './notifications/push';
