/**
 * Firestore security rules tests.
 * Run with: npm run test:rules   (starts the Firestore emulator; needs Java)
 */
import { readFileSync } from 'fs';
import { resolve } from 'path';
import {
  assertFails,
  assertSucceeds,
  initializeTestEnvironment,
  RulesTestEnvironment,
} from '@firebase/rules-unit-testing';
import {
  doc, setDoc, updateDoc, getDoc, getDocs, deleteDoc, serverTimestamp, increment,
  collection, query, where, orderBy, limit,
} from 'firebase/firestore';

let env: RulesTestEnvironment;

const ALICE = 'alice';
const BOB = 'bob';
const ADMIN = 'admin1';

function newProfile(uid: string) {
  return {
    uid,
    email: `${uid}@example.com`,
    displayName: uid,
    createdAt: serverTimestamp(),
    subscription: 'free',
    favoritesCount: 0,
    searchCount: 0,
  };
}

beforeAll(async () => {
  env = await initializeTestEnvironment({
    projectId: 'demo-scentia',
    firestore: { rules: readFileSync(resolve(__dirname, '../../firestore/firestore.rules'), 'utf8') },
  });
});

afterAll(async () => {
  await env.cleanup();
});

beforeEach(async () => {
  await env.clearFirestore();
  await env.withSecurityRulesDisabled(async (ctx) => {
    const db = ctx.firestore();
    await setDoc(doc(db, 'users', ALICE), { ...newProfile(ALICE), createdAt: new Date() });
    await setDoc(doc(db, 'users', BOB), { ...newProfile(BOB), createdAt: new Date() });
    await setDoc(doc(db, 'admins', ADMIN), { role: 'admin' });
    await setDoc(doc(db, 'referrals', BOB), { code: 'SCTBOB12', uid: BOB, uses: 0, maxUses: 50, rewardDays: 30 });
  });
});

const as = (uid: string) => env.authenticatedContext(uid).firestore();
const anon = () => env.unauthenticatedContext().firestore();

describe('users/{uid} create', () => {
  test('owner can create a free profile with zeroed counters', async () => {
    await assertSucceeds(setDoc(doc(as('carol'), 'users', 'carol'), newProfile('carol')));
  });

  test('cannot create a profile already on premium', async () => {
    await assertFails(setDoc(doc(as('carol'), 'users', 'carol'), { ...newProfile('carol'), subscription: 'premium' }));
  });

  test('cannot create a profile with pre-filled counters', async () => {
    await assertFails(setDoc(doc(as('carol'), 'users', 'carol'), { ...newProfile('carol'), searchCount: -100 }));
  });

  test('cannot create a profile with extra fields (e.g. stripeCustomerId)', async () => {
    await assertFails(setDoc(doc(as('carol'), 'users', 'carol'), { ...newProfile('carol'), stripeCustomerId: 'cus_x' }));
  });

  test('cannot create someone else\'s profile', async () => {
    await assertFails(setDoc(doc(as('carol'), 'users', 'dave'), newProfile('dave')));
  });
});

describe('users/{uid} update by owner', () => {
  test('can change displayName, photoURL, language and push settings', async () => {
    await assertSucceeds(updateDoc(doc(as(ALICE), 'users', ALICE), {
      displayName: 'Alice A.',
      photoURL: 'https://example.com/a.png',
      language: 'tr',
      expoPushToken: 'ExponentPushToken[x]',
      pushEnabled: true,
      pushRegisteredAt: new Date(),
    }));
  });

  test('cannot grant themselves premium', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { subscription: 'premium' }));
  });

  test('cannot extend their own premium expiry', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { subscriptionExpiresAt: new Date(2099, 0, 1) }));
  });

  test('cannot reset their usage counters', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { monthlySearchCount: 0, dailySearchCount: 0 }));
  });

  test('cannot touch favoritesCount / searchCount', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { favoritesCount: increment(1) }));
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { searchCount: increment(1) }));
  });

  test('cannot set referral fields', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { referredBy: BOB }));
  });

  test('cannot set Stripe ids', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', ALICE), { stripeSubscriptionId: 'sub_x' }));
  });

  test('cannot update another user', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'users', BOB), { displayName: 'hacked' }));
  });

  test('cannot delete own user doc (deletion goes through account deletion)', async () => {
    await assertFails(deleteDoc(doc(as(ALICE), 'users', ALICE)));
  });
});

describe('users/{uid} admin access', () => {
  test('admin can change a user\'s subscription', async () => {
    await assertSucceeds(updateDoc(doc(as(ADMIN), 'users', ALICE), { subscription: 'premium' }));
  });

  test('admin can read any user', async () => {
    await assertSucceeds(getDoc(doc(as(ADMIN), 'users', ALICE)));
  });

  test('non-admin cannot read another user', async () => {
    await assertFails(getDoc(doc(as(ALICE), 'users', BOB)));
  });

  test('a user cannot make themselves admin', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'admins', ALICE), { role: 'admin' }));
  });
});

describe('favorites and searches', () => {
  test('owner can save a favorite', async () => {
    await assertSucceeds(setDoc(doc(as(ALICE), 'users', ALICE, 'favorites', 'f1'), {
      name: 'Sauvage', house: 'Dior', savedAt: serverTimestamp(),
    }));
  });

  test('others cannot read or write my favorites', async () => {
    await assertFails(getDoc(doc(as(BOB), 'users', ALICE, 'favorites', 'f1')));
    await assertFails(setDoc(doc(as(BOB), 'users', ALICE, 'favorites', 'f2'), { name: 'x', house: 'y' }));
  });

  test('a favorite needs a name and a house', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'users', ALICE, 'favorites', 'f3'), { foo: 'bar' }));
  });

  test('owner can save a search', async () => {
    await assertSucceeds(setDoc(doc(as(ALICE), 'users', ALICE, 'searches', 's1'), {
      uid: ALICE, params: { notes: ['rose'] }, results: [], createdAt: serverTimestamp(),
    }));
  });

  test('a search must belong to its owner', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'users', ALICE, 'searches', 's2'), {
      uid: BOB, params: {}, results: [], createdAt: serverTimestamp(),
    }));
  });
});

describe('referrals/{uid}', () => {
  test('owner can create their referral code with standard values', async () => {
    await assertSucceeds(setDoc(doc(as(ALICE), 'referrals', ALICE), {
      code: 'SCTALICE', uid: ALICE, uses: 0, maxUses: 50, rewardDays: 30, createdAt: serverTimestamp(),
    }));
  });

  test('cannot create a referral with a huge reward', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'referrals', ALICE), {
      code: 'SCTALICE', uid: ALICE, uses: 0, maxUses: 50, rewardDays: 3650, createdAt: serverTimestamp(),
    }));
  });

  test('cannot create a referral for someone else', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'referrals', 'carol'), {
      code: 'SCTCAROL', uid: 'carol', uses: 0, maxUses: 50, rewardDays: 30, createdAt: serverTimestamp(),
    }));
  });

  test('nobody can update a referral from the client (not even the owner)', async () => {
    await assertFails(updateDoc(doc(as(ALICE), 'referrals', BOB), { uses: increment(1) }));
    await assertFails(updateDoc(doc(as(BOB), 'referrals', BOB), { uses: 0, maxUses: 100000 }));
  });

  test('signed-in users can read referrals (to look up a code)', async () => {
    await assertSucceeds(getDoc(doc(as(ALICE), 'referrals', BOB)));
  });

  test('signed-out users cannot read referrals', async () => {
    await assertFails(getDoc(doc(anon(), 'referrals', BOB)));
  });
});

describe('analytics', () => {
  test('signed-in user can log a small event', async () => {
    await assertSucceeds(setDoc(doc(as(ALICE), 'analytics', 'e1'), {
      event: 'search', uid: ALICE, props: { notes: 3 }, ts: serverTimestamp(),
    }));
  });

  test('cannot log an event as someone else', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'analytics', 'e2'), {
      event: 'search', uid: BOB, props: {}, ts: serverTimestamp(),
    }));
  });

  test('cannot read analytics', async () => {
    await assertFails(getDoc(doc(as(ALICE), 'analytics', 'e1')));
  });
});

describe('server-only collections', () => {
  test('clients cannot read or write stripeEvents', async () => {
    await assertFails(getDoc(doc(as(ALICE), 'stripeEvents', 'evt_1')));
    await assertFails(setDoc(doc(as(ALICE), 'stripeEvents', 'evt_1'), { processed: true }));
  });

  test('clients cannot read or write the source cache', async () => {
    await assertFails(getDoc(doc(as(ALICE), 'sourceCache', 'k1')));
    await assertFails(setDoc(doc(as(ALICE), 'sourceCache', 'k1'), { ids: [] }));
  });
});

describe('catalog', () => {
  beforeEach(async () => {
    await env.withSecurityRulesDisabled(async (ctx) => {
      const db = ctx.firestore();
      await setDoc(doc(db, 'catalog', 'tom-ford--oud-wood'), { name: 'Oud Wood', house: 'Tom Ford', status: 'published', saveCount: 3 });
      await setDoc(doc(db, 'catalog', 'hidden--one'), { name: 'Hidden', house: 'X', status: 'hidden', saveCount: 0 });
    });
  });

  test('published records are public (also signed out, for the web)', async () => {
    await assertSucceeds(getDoc(doc(anon(), 'catalog', 'tom-ford--oud-wood')));
    await assertSucceeds(getDoc(doc(as(ALICE), 'catalog', 'tom-ford--oud-wood')));
  });

  test('a published-only query is allowed', async () => {
    await assertSucceeds(getDocs(query(collection(anon(), 'catalog'), where('status', '==', 'published'), orderBy('saveCount', 'desc'), limit(5))));
  });

  test('hidden records are visible to admins only', async () => {
    await assertFails(getDoc(doc(as(ALICE), 'catalog', 'hidden--one')));
    await assertSucceeds(getDoc(doc(as(ADMIN), 'catalog', 'hidden--one')));
  });

  test('only admins write the catalog', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'catalog', 'x--y'), { name: 'y', house: 'x', status: 'published' }));
    await assertFails(updateDoc(doc(as(ALICE), 'catalog', 'tom-ford--oud-wood'), { saveCount: 999 }));
    await assertSucceeds(updateDoc(doc(as(ADMIN), 'catalog', 'tom-ford--oud-wood'), { status: 'hidden' }));
  });
});

describe('catalogSubmissions', () => {
  const suggestion = (uid: string) => ({
    uid, name: 'Oud Satin Mood', house: 'Maison Francis Kurkdjian', year: 2015,
    notes: { top: ['Violet'], heart: ['Rose', 'Oud'], base: ['Vanilla', 'Benzoin'] },
    comment: 'Missing from search', status: 'pending', createdAt: serverTimestamp(),
  });

  test('a signed-in user can suggest a fragrance', async () => {
    await assertSucceeds(setDoc(doc(as(ALICE), 'catalogSubmissions', 's1'), suggestion(ALICE)));
  });

  test('cannot suggest on behalf of someone else or pre-approve it', async () => {
    await assertFails(setDoc(doc(as(ALICE), 'catalogSubmissions', 's2'), suggestion(BOB)));
    await assertFails(setDoc(doc(as(ALICE), 'catalogSubmissions', 's3'), { ...suggestion(ALICE), status: 'approved' }));
  });

  test('name and house are required; extra fields are rejected', async () => {
    const { name, ...noName } = suggestion(ALICE);
    await assertFails(setDoc(doc(as(ALICE), 'catalogSubmissions', 's4'), noName));
    await assertFails(setDoc(doc(as(ALICE), 'catalogSubmissions', 's5'), { ...suggestion(ALICE), catalogId: 'x' }));
  });

  test('users read only their own suggestions and cannot edit them', async () => {
    await env.withSecurityRulesDisabled(async (ctx) => {
      await setDoc(doc(ctx.firestore(), 'catalogSubmissions', 'mine'), { ...suggestion(ALICE), createdAt: new Date() });
    });
    await assertSucceeds(getDoc(doc(as(ALICE), 'catalogSubmissions', 'mine')));
    await assertFails(getDoc(doc(as(BOB), 'catalogSubmissions', 'mine')));
    await assertFails(updateDoc(doc(as(ALICE), 'catalogSubmissions', 'mine'), { status: 'approved' }));
    await assertSucceeds(getDoc(doc(as(ADMIN), 'catalogSubmissions', 'mine')));
  });

  test('signed-out users cannot suggest', async () => {
    await assertFails(setDoc(doc(anon(), 'catalogSubmissions', 's6'), suggestion('nobody')));
  });
});
