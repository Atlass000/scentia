// A tiny stand-in for the Scentia API so browser tests never need PostgreSQL or the internet.
// It serves the real note vocabulary and a few fixed fragrances, including one with hostile text.
import { readFileSync } from 'node:fs';
import { createServer } from 'node:http';

const vocabulary = JSON.parse(
  readFileSync(new URL('../../api/src/Scentia.Catalog/Application/notes.json', import.meta.url), 'utf8'),
);

const pyramid = (top, heart, base, other = []) => ({
  top: top.map((name) => ({ id: name.toLowerCase(), name })),
  heart: heart.map((name) => ({ id: name.toLowerCase(), name })),
  base: base.map((name) => ({ id: name.toLowerCase(), name })),
  other: other.map((name) => ({ id: null, name })),
});

const fragrances = {
  'tom-ford--oud-wood': {
    id: 'tom-ford--oud-wood', name: 'Oud Wood', house: 'Tom Ford', year: 2007, concentration: 'Eau de Parfum',
    gender: 'unisex', category: 'niche', family: 'Woody', description: 'A smoky, warm wood.', perfumers: ['Richard Herpin'],
    notes: pyramid(['Rosewood', 'Cardamom'], ['Oud', 'Sandalwood'], ['Vanilla', 'Amber'], ['Mystery Note']),
    accords: [{ name: 'woody', strength: 100 }, { name: 'smoky', strength: 70 }],
    sources: [{ source: 'scento', url: 'https://www.scento.com/perfumes/tom-ford-oud-wood', attribution: 'Data: Scento (scento.com)', license: 'x' }],
  },
  'demo--photo': {
    id: 'demo--photo', name: 'Photo Study', house: 'Demo House', year: 2021, concentration: 'Eau de Parfum', gender: 'unisex', category: 'niche', family: 'Woody',
    description: 'Fixture with an open-licence photo.', perfumers: [], notes: pyramid(['Lemon'], ['Cedar'], ['Musk'], []), accords: [{ name: 'woody', strength: 80 }],
    sources: [{ source: 'wikidata', url: 'https://www.wikidata.org/wiki/Q1', attribution: 'Data: Wikidata (CC0)', license: 'CC0' }],
    photo: { url: '/api/v1/fragrances/demo--photo/photo', licence: 'CC BY-SA 4.0', author: 'Jane Photographer', sourceUrl: 'https://commons.wikimedia.org/wiki/File:Q1.jpg' },
  },
  ...Object.fromEntries([
    ['demo--rose', 'Rose Study', 'Floral', ['Bergamot'], ['Rose', 'Jasmine'], ['Musk']],
    ['demo--jasmine', 'Jasmine Study', 'Floral', ['Pear'], ['Jasmine'], ['Amber']],
    ['demo--lily', 'Lily Study', 'Fresh', ['Lemon'], ['Lily', 'Iris'], ['Cedar']],
    ['demo--daisy', 'Daisy Study', 'Floral', ['Chamomile'], ['Daisy'], ['Musk']],
    ['demo--lilac', 'Lilac Study', 'Floral', ['Pear'], ['Lilac'], ['Amber']],
    ['demo--lavender', 'Lavender Study', 'Aromatic', ['Lavender'], ['Sage'], ['Tonka']],
  ].map(([id, name, family, top, heart, base]) => [id, {
    id, name, house: 'Demo House', year: 2020, concentration: 'Eau de Parfum', gender: 'unisex', category: 'niche', family,
    description: 'Fixture.', perfumers: [], notes: pyramid(top, heart, base, []), accords: [{ name: 'floral', strength: 90 }],
    sources: [{ source: 'scento', url: 'https://www.scento.com/perfumes/demo', attribution: 'Data: Scento (scento.com)', license: 'x' }],
  }])),
  'evil--xss': {
    id: 'evil--xss', name: '<img src=x onerror="window.__pwned=1">Evil', house: '<script>window.__pwned=1</script>', year: null,
    concentration: null, gender: null, category: null, family: null,
    description: '<b>bold</b> <img src=x onerror="window.__pwned=1">', perfumers: [],
    notes: pyramid([], ['Coffee'], []), accords: [],
    sources: [{ source: 'scento', url: 'javascript:window.__pwned=1', attribution: 'Data: Scento (scento.com)', license: 'x' }],
  },
};

// Signed-in state is a cookie `mock-session=<user>`; each user has own favorites and history.
const sessions = new Map();
const userOf = (request) => {
  const m = /(?:^|;\s*)mock-session=([\w-]+)/.exec(request.headers.cookie ?? '');
  if (!m) return null;
  if (!sessions.has(m[1])) sessions.set(m[1], { favorites: new Set(), history: [], plan: m[1].startsWith('paid') ? 'premium' : undefined });
  return { id: m[1], ...sessions.get(m[1]) };
};
const summary = (id) => ({ fragranceId: id, name: fragrances[id].name, house: fragrances[id].house, savedAt: '2026-12-10T10:00:00Z' });

const marketing = new Map();
const adminHidden = new Set();
const staging = [
  { id: 'st-1', name: 'Wikidata Rose', brand: 'Open House', year: 2015, source: 'wikidata', sourceId: 'Q1', licence: 'CC0', author: 'Wikidata contributors', retrievedAt: '2026-12-20T03:00:00Z', status: 'pending',
    photo: { url: '/photos/q1.jpg', licence: 'CC BY-SA 4.0', author: 'Jane Photographer', sourceUrl: 'https://commons.wikimedia.org/wiki/File:Q1.jpg' } },
  { id: 'st-2', name: 'Plain Cedar', brand: 'Open House', year: null, source: 'wikidata', sourceId: 'Q2', licence: 'CC0', author: 'Wikidata contributors', retrievedAt: '2026-12-20T03:00:00Z', status: 'pending', photo: null },
  { id: 'st-3', name: 'Old Violet', brand: 'Open House', year: 1999, source: 'openbeautyfacts', sourceId: 'B3', licence: 'ODbL', author: 'OBF contributors', retrievedAt: '2026-12-19T03:00:00Z', status: 'approved', photo: null },
];
const adminLocked = new Set();

const json = (response, status, body, extra = {}) => {
  response.writeHead(status, { 'Content-Type': 'application/json', ...extra });
  response.end(JSON.stringify(body));
};


// Community (F5): ratings, reviews, nicknames, collections, reports and the moderation queue. In memory, shared by all mock users.
// F7 shops and prices (in memory). One fragrance has prices so the e2e can read them.
const invites = [];
let pilotOn = false;
const shops = [{ id: 'parfum-evi', name: 'Parfum Evi', siteUrl: 'https://parfum-evi.example', status: 'active', note: 'Written yes: docs/INTEGRATIONS.md', keepHistory: true }, { id: 'koku-dukkani', name: 'Koku Dukkani', siteUrl: 'https://koku.example', status: 'active', note: null, keepHistory: false }, { id: 'esans-atolyesi', name: 'Esans Atolyesi', siteUrl: 'https://esans.example', status: 'active', note: 'Written yes: docs/INTEGRATIONS.md', keepHistory: true }];
const hoursAgo = (h) => new Date(Date.now() - h * 3_600_000).toISOString();
const priceRows = [
  { id: 'o1', fragranceId: 'tom-ford--oud-wood', sellerId: 'parfum-evi', url: 'https://parfum-evi.example/oud', price: 8450, sizeMl: 50, fresh: 'fresh', checkedAt: hoursAgo(2), sponsored: false },
  { id: 'o2', fragranceId: 'tom-ford--oud-wood', sellerId: 'koku-dukkani', url: 'https://koku.example/oud', price: 7900, sizeMl: 50, fresh: 'hidden', checkedAt: hoursAgo(90), sponsored: false },
  { id: 'o3', fragranceId: 'tom-ford--oud-wood', sellerId: 'esans-atolyesi', url: 'https://esans.example/oud-100', price: 14900, sizeMl: 100, fresh: 'fresh', checkedAt: hoursAgo(3), sponsored: false, history: { building: true, windows: [] } },
];
const pricePoints = [
  { id: 1, fragranceId: 'tom-ford--oud-wood', variantId: 'tom-ford--oud-wood--edp', sellerId: 'parfum-evi', sizeMl: 50, price: 50, seenAt: '2026-12-10T09:00:00Z', source: 'feed', retracted: false },
  { id: 2, fragranceId: 'tom-ford--oud-wood', variantId: 'tom-ford--oud-wood--edp', sellerId: 'parfum-evi', sizeMl: 50, price: 8450, seenAt: '2026-12-11T09:00:00Z', source: 'feed', retracted: false },
];
// F7 follow-up: rows waiting for a human, and the rules an admin confirmed.
const matchQueue = [
  { id: '11111111-1111-4111-8111-111111111111', sellerId: 'parfum-evi', feedBrand: 'Tom Ford', feedName: 'Oud Wood EDT', sizeMl: 50, url: 'https://parfum-evi.example/oud-edt', price: 8300, status: 'pending', createdAt: '2026-12-20T08:00:00Z', lastSeenAt: '2026-12-20T08:00:00Z',
    candidates: [{ variantId: 'tom-ford--oud-wood--edp', label: 'Tom Ford Oud Wood EDP', confidence: 0.75, reasons: ['same_brand', 'same_name', 'concentration_differs'] }, { variantId: 'tom-ford--oud-wood--parfum', label: 'Tom Ford Oud Wood Parfum', confidence: 0.64, reasons: ['same_brand', 'name_close'] }] },
];
const matchRules = [{ id: '22222222-2222-4222-8222-222222222222', sellerId: 'koku-dukkani', feedBrand: 'Dior', feedName: 'Sauvage', sizeMl: 100, variantId: 'dior--sauvage--edt', label: 'Dior Sauvage EDT', createdAt: '2026-12-19T09:00:00Z' }];
const community = { ratings: new Map(), nicknames: new Map(), reviews: [], collections: [], reports: [] };
const ratingsOf = (fid) => [...(community.ratings.get(fid) ?? new Map()).entries()];
const nicknameOf = (id) => community.nicknames.get(id) ?? '';
const itemViews = (c) => c.items.filter((i) => fragrances[i]).map((i) => ({ id: i, name: fragrances[i].name, house: fragrances[i].house }));
const problem = (response, status, title) => json(response, status, { title, status });
const handleCommunity = (request, response, url, user, readJson) => {
  const path = url.pathname;
  const method = request.method;
  const summary = (fid) => {
    const r = ratingsOf(fid);
    const sum = r.reduce((a, [, v]) => a + v, 0);
    const enough = r.length >= 5;
    return { fragranceId: fid, ratingCount: r.length, average: enough ? Math.round((sum / r.length) * 10) / 10 : null, enoughRatings: enough, score: null, confidence: 'none', savers: null, scoreUpdatedAt: null };
  };
  if (path === '/api/v1/rankings' && method === 'GET') {
    const kind = url.searchParams.get('kind');
    if (!['top', 'saved', 'rising'].includes(kind ?? '')) return problem(response, 400, 'Unknown ranking or filter.'), true;
    const empty = { kind, page: 1, pageSize: 20, total: 0, enoughData: false, updatedAt: null, items: [], familyOptions: ['Woody'], brandOptions: [{ slug: 'tom-ford', name: 'Tom Ford' }] };
    if (kind !== 'top') return json(response, 200, empty), true;
    if (url.searchParams.get('brand') && url.searchParams.get('brand') !== 'tom-ford') return json(response, 200, empty), true;
    const items = [{ rank: 1, fragranceId: 'tom-ford--oud-wood', name: 'Oud Wood', house: 'Tom Ford', score: 4.5, confidence: 'fair', raters: 24, savers: null, trend: null }];
    return json(response, 200, { ...empty, total: 1, enoughData: true, updatedAt: '2026-12-19T03:00:00Z', items }), true;
  }
  let m = /^\/api\/v1\/fragrances\/([a-z0-9-]+)\/community$/.exec(path);
  if (m && method === 'GET') return fragrances[m[1]] ? (json(response, 200, summary(m[1])), true) : (problem(response, 404, 'Not Found'), true);
  m = /^\/api\/v1\/fragrances\/([a-z0-9-]+)\/reviews$/.exec(path);
  if (m && method === 'GET') {
    if (!fragrances[m[1]]) return problem(response, 404, 'Not Found'), true;
    const published = community.reviews.filter((r) => r.fragranceId === m[1] && r.status === 'published').reverse();
    const page = Number(url.searchParams.get('page') ?? 1);
    const items = published.slice((page - 1) * 10, page * 10).map((r) => ({
      id: r.id, nickname: nicknameOf(r.userId), stars: community.ratings.get(r.fragranceId)?.get(r.userId) ?? null, text: r.text, chips: r.chips, createdAt: r.createdAt,
    }));
    return json(response, 200, { items, page, pageSize: 10, total: published.length }), true;
  }
  m = /^\/api\/v1\/collections\/([0-9a-f-]{36})$/.exec(path);
  if (m && method === 'GET') {
    const c = community.collections.find((x) => x.id === m[1]);
    if (!c || !c.isPublic || c.hidden || c.held) return problem(response, 404, 'Not Found'), true;
    return json(response, 200, { id: c.id, name: c.name, description: c.description, owner: nicknameOf(c.userId), items: itemViews(c) }), true;
  }
  const isWrite = /^\/api\/v1\/fragrances\/[a-z0-9-]+\/(rating|review)$/.test(path) || path === '/api/v1/reports';
  if (!(path.startsWith('/api/v1/me/nickname') || path.startsWith('/api/v1/me/collections') || /^\/api\/v1\/me\/fragrances\/[a-z0-9-]+\/(rating|review)$/.test(path) || isWrite)) return false;
  if (!user) return problem(response, 401, 'Unauthorized'), true;
  if (path === '/api/v1/me/nickname' && method === 'GET') return json(response, 200, { nickname: community.nicknames.get(user.id) ?? null }), true;
  if (path === '/api/v1/me/nickname' && method === 'PUT') {
    readJson((body) => {
      const name = String(body.nickname ?? '').trim();
      if (!/^[\p{L}\p{N}_.-]{3,24}$/u.test(name) || /^admin$/i.test(name)) return problem(response, 400, 'Use 3 to 24 letters, digits, dots, dashes or underscores, with at least one letter.');
      if ([...community.nicknames].some(([id, n]) => id !== user.id && n.toLowerCase() === name.toLowerCase())) return problem(response, 409, 'That nickname is taken.');
      if (community.nicknames.has(user.id) && community.nicknames.get(user.id).toLowerCase() !== name.toLowerCase()) return problem(response, 409, 'A nickname can be changed once a month.');
      community.nicknames.set(user.id, name);
      json(response, 200, { nickname: name });
    });
    return true;
  }
  m = /^\/api\/v1\/(?:me\/)?fragrances\/([a-z0-9-]+)\/rating$/.exec(path);
  if (m) {
    if (!fragrances[m[1]]) return problem(response, 404, 'Not Found'), true;
    const byUser = community.ratings.get(m[1]) ?? new Map();
    community.ratings.set(m[1], byUser);
    if (method === 'GET') return json(response, 200, { fragranceId: m[1], stars: byUser.get(user.id) ?? null }), true;
    if (method === 'DELETE') { byUser.delete(user.id); response.writeHead(204).end(); return true; }
    readJson((body) => {
      if (![1, 2, 3, 4, 5].includes(body.stars)) return problem(response, 400, 'Stars must be a whole number from 1 to 5.');
      byUser.set(user.id, body.stars);
      json(response, 200, summary(m[1]));
    });
    return true;
  }
  m = /^\/api\/v1\/(?:me\/)?fragrances\/([a-z0-9-]+)\/review$/.exec(path);
  if (m) {
    const fid = m[1];
    const mine = community.reviews.find((r) => r.fragranceId === fid && r.userId === user.id);
    const view = (r) => (r ? { fragranceId: fid, text: r.text, chips: r.chips, status: r.status, reason: r.reason ?? null } : null);
    if (method === 'GET') return json(response, 200, { review: view(mine) }), true;
    if (method === 'DELETE') { community.reviews = community.reviews.filter((r) => r !== mine); response.writeHead(204).end(); return true; }
    readJson((body) => {
      const text = String(body.text ?? '').trim();
      if (text.length < 20) return problem(response, 400, 'A review needs at least 20 characters.');
      if (/https?:|www\./i.test(text)) return problem(response, 400, 'Links and addresses are not allowed in reviews.');
      if (!community.nicknames.has(user.id)) return problem(response, 409, 'Choose a nickname first.');
      if (!community.ratings.get(fid)?.has(user.id)) return problem(response, 409, 'Rate the fragrance first.');
      const status = user.id.startsWith('newbie') ? 'pending' : 'published';
      const review = mine ?? { id: crypto.randomUUID(), userId: user.id, fragranceId: fid, createdAt: new Date().toISOString() };
      Object.assign(review, { text, chips: body.chips ?? [], status, reason: null });
      if (!mine) community.reviews.push(review);
      json(response, 200, { review: view(review) });
    });
    return true;
  }
  if (path === '/api/v1/reports' && method === 'POST') {
    readJson((body) => {
      if (!['spam', 'abuse', 'offtopic', 'personal', 'other'].includes(body.reason)) return problem(response, 400, 'Choose a reason (spam, abuse, offtopic, personal, other); a note has at most 200 characters.');
      if (community.reports.some((r) => r.by === user.id && r.target === body.targetId)) return problem(response, 409, 'You already reported this.');
      community.reports.push({ by: user.id, target: body.targetId, type: body.targetType });
      response.writeHead(204).end();
    });
    return true;
  }
  if (path === '/api/v1/me/collections' && method === 'GET') {
    return json(response, 200, { items: community.collections.filter((c) => c.userId === user.id).map((c) => ({ id: c.id, name: c.name, description: c.description, isPublic: c.isPublic, held: Boolean(c.held), hidden: c.hidden, reason: c.reason ?? null, items: c.items.length })) }), true;
  }
  if (path === '/api/v1/me/collections' && method === 'POST') {
    readJson((body) => {
      const name = String(body.name ?? '').trim();
      if (name.length < 2 || name.length > 60) return problem(response, 400, 'A name needs 2 to 60 plain characters, without links.');
      if (body.isPublic && !community.nicknames.has(user.id)) return problem(response, 409, 'Choose a nickname before sharing a collection.');
      const c = { id: crypto.randomUUID(), userId: user.id, name, description: String(body.description ?? ''), isPublic: Boolean(body.isPublic), hidden: false, items: [] };
      // Like the API, the first public collections of an account wait for a moderator; in the mock only users named held-* are held.
      c.held = c.isPublic && user.id.startsWith('held-');
      community.collections.push(c);
      json(response, 200, { id: c.id });
    });
    return true;
  }
  m = /^\/api\/v1\/me\/collections\/([0-9a-f-]{36})(?:\/items\/([a-z0-9-]+))?$/.exec(path);
  if (m) {
    const c = community.collections.find((x) => x.id === m[1] && x.userId === user.id);
    if (!c) return problem(response, 404, 'Not Found'), true;
    if (m[2]) {
      if (method === 'PUT') {
        if (!fragrances[m[2]]) return problem(response, 404, 'Not Found'), true;
        if (!c.items.includes(m[2])) c.items.push(m[2]);
      } else c.items = c.items.filter((i) => i !== m[2]);
      response.writeHead(204).end();
      return true;
    }
    if (method === 'GET') return json(response, 200, { id: c.id, name: c.name, description: c.description, isPublic: c.isPublic, held: Boolean(c.held), hidden: c.hidden, reason: c.reason ?? null, items: itemViews(c) }), true;
    if (method === 'DELETE') { community.collections = community.collections.filter((x) => x !== c); response.writeHead(204).end(); return true; }
    readJson((body) => {
      if (body.isPublic && !community.nicknames.has(user.id)) return problem(response, 409, 'Choose a nickname before sharing a collection.');
      Object.assign(c, { name: body.name ?? c.name, description: body.description ?? c.description, isPublic: Boolean(body.isPublic) });
      response.writeHead(204).end();
    });
    return true;
  }
  return false;
};

createServer((request, response) => {
  const url = new URL(request.url ?? '/', 'http://localhost');
  const lang = url.searchParams.get('lang') === 'tr' ? 'tr' : 'en';
  if (url.pathname === '/health') return json(response, 200, { status: 'ok' });
  const user = userOf(request);
  const pending = /(?:^|;\s*)mock-pending=(verify|setup)/.exec(request.headers.cookie ?? '')?.[1];
  const readJson = (then) => {
    let raw = '';
    request.on('data', (c) => (raw += c));
    request.on('end', () => then(JSON.parse(raw || '{}')));
  };
  const recoveryCodes = Array.from({ length: 10 }, (_, i) => `ABCD-EFGH-JKMN-PQ${String(i).padStart(2, '0')}`);
  if (url.pathname === '/api/v1/auth/pilot') return json(response, 200, { inviteRequired: pilotOn, feedbackEmail: pilotOn ? 'feedback@example.com' : null });
  if (url.pathname === '/api/v1/__test/pilot') { pilotOn = url.searchParams.get('on') === '1'; return json(response, 200, { inviteRequired: pilotOn }); }
  if (url.pathname === '/api/v1/auth/login' && request.method === 'POST') {
    return readJson((body) => {
      const state = String(body.email ?? '').startsWith('tf-setup') ? 'setup' : 'verify';
      json(response, 200, { twoFactor: state }, { 'Set-Cookie': `mock-pending=${state}; Path=/` });
    });
  }
  if (url.pathname.startsWith('/api/v1/auth/two-factor')) {
    if (!pending) return json(response, 401, { title: 'The sign-in step has expired. Sign in again.', status: 401 });
    if (url.pathname === '/api/v1/auth/two-factor') return json(response, 200, { state: pending });
    if (url.pathname.endsWith('/setup')) {
      return json(response, 200, { sharedKey: 'ABCD EFGH IJKL MNOP QRST UVWX YZ23 4567', otpAuthUri: 'otpauth://totp/Scentia:ada%40example.test?secret=ABCDEFGHIJKLMNOPQRSTUVWXYZ234567&issuer=Scentia' });
    }
    return readJson((body) => {
      const ok = body.code === '123456' || (body.recoveryCode && recoveryCodes.includes(String(body.recoveryCode)));
      if (!ok) return json(response, 401, { title: 'The code is not correct, or the account is temporarily locked.', status: 401 });
      const cookie = 'mock-session=two-factor-user; Path=/';
      if (url.pathname.endsWith('/enable')) return json(response, 200, { user: {}, recoveryCodes }, { 'Set-Cookie': cookie });
      return json(response, 200, { user: {} }, { 'Set-Cookie': cookie });
    });
  }
  if (url.pathname === '/api/v1/marketing/unsubscribe' && request.method === 'POST') {
    let raw = '';
    request.on('data', (c) => (raw += c));
    request.on('end', () => {
      const token = url.searchParams.get('token') ?? JSON.parse(raw || '{}').token;
      if (token === 'good-token') json(response, 200, { message: 'You are unsubscribed.' });
      else json(response, 400, { title: 'The link is invalid or has expired.', status: 400 });
    });
    return;
  }
  // F7: public offers of one fragrance (the same shape the API sends) and the admin lists below.
  // Our own copy of an approved photo (a 16x16 PNG), served like the real endpoint: long cache, nosniff.
  if (url.pathname === '/api/v1/fragrances/demo--photo/photo') {
    response.writeHead(200, { 'Content-Type': 'image/png', 'Cache-Control': 'public, max-age=31536000, immutable', 'X-Content-Type-Options': 'nosniff' });
    return response.end(Buffer.from('iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAIAAACQkWg2AAAAFklEQVR4nGM4sSCKJMQwqmFUw/DVAACpb8IQU8Yr0gAAAABJRU5ErkJggg==', 'base64'));
  }
  const publicOffers = /^\/api\/v1\/fragrances\/([a-z0-9-]+)\/offers$/.exec(url.pathname);
  if (publicOffers && request.method === 'GET') {
    if (!fragrances[publicOffers[1]]) return problem(response, 404, 'Not Found');
    const live = shops.filter((s) => s.status === 'active');
    const rows = priceRows.filter((o) => o.fragranceId === publicOffers[1] && live.some((s) => s.id === o.sellerId)).map((o) => ({
      sellerId: o.sellerId, seller: live.find((s) => s.id === o.sellerId).name, url: o.url, price: o.fresh === 'hidden' ? null : o.price, currency: o.fresh === 'hidden' ? null : 'TRY',
      sizeMl: o.sizeMl, variant: 'Eau de Parfum', freshness: o.fresh, checkedAt: o.checkedAt, inStock: null, sponsored: o.sponsored,
      ...(o.fresh === 'hidden' ? {} : { history: o.history ?? { building: false, windows: [{ days: 30, min: 8200, minSince: '2026-12-01T09:00:00Z', max: 8600, maxSince: '2026-11-25T09:00:00Z', points: 4 }, { days: 90, min: 8050, minSince: '2026-10-20T09:00:00Z', max: 8900, maxSince: '2026-10-01T09:00:00Z', points: 7 }] } }),
    })).sort((a, b) => (a.price === null) - (b.price === null) || (a.price ?? 0) - (b.price ?? 0));
    return json(response, 200, { fragranceId: publicOffers[1], offers: rows, hasSponsored: rows.some((r) => r.sponsored) });
  }
  if (handleCommunity(request, response, url, user, readJson)) return;
  if (url.pathname.startsWith('/api/v1/me')) {
    if (!user) return json(response, 401, { title: 'Unauthorized', status: 401 });
    if (url.pathname === '/api/v1/me/two-factor') return json(response, 200, { enabled: true, recoveryCodesLeft: 7 });
    if (url.pathname === '/api/v1/me/two-factor/recovery-codes') {
      return readJson((body) => (body.password === 'right-password'
        ? json(response, 200, { recoveryCodes })
        : json(response, 400, { title: 'The password is not correct.', status: 400 })));
    }
    if (url.pathname === '/api/v1/me/marketing') {
      if (request.method === 'GET') return json(response, 200, { optIn: marketing.get(user.id) === true });
      let raw = '';
      request.on('data', (c) => (raw += c));
      request.on('end', () => {
        const optIn = JSON.parse(raw || '{}').optIn;
        marketing.set(user.id, optIn === true);
        json(response, 200, { optIn: optIn === true });
      });
      return;
    }
    if (url.pathname === '/api/v1/me') return json(response, 200, { id: user.id, email: `${user.id}@example.test`, displayName: 'Ada' });
    if (url.pathname === '/api/v1/me/subscription') {
      return json(response, 200, { plan: user.plan ?? 'free', status: user.plan ? 'active' : 'none', renewsOrEndsAt: user.plan ? '2027-01-10T00:00:00Z' : null, cancelAtPeriodEnd: false, canManage: !!user.plan });
    }
    if (url.pathname === '/api/v1/me/referral' && request.method === 'GET') {
      return json(response, 200, { code: 'ABCD2345', uses: 2, maxUses: 50, rewardDays: 30, earnedDays: 60, inviterCapDays: 360, redeemed: false, rewardPending: false, canRedeem: true, grantEndsAt: null });
    }
    if (url.pathname === '/api/v1/me/referral/redeem' && request.method === 'POST') {
      let body = '';
      request.on('data', (c) => (body += c));
      request.on('end', () => {
        const code = JSON.parse(body || '{}').code;
        if (code === 'GOOD2345') return json(response, 200, { code: 'ABCD2345', uses: 2, maxUses: 50, rewardDays: 30, earnedDays: 60, inviterCapDays: 360, redeemed: true, rewardPending: true, canRedeem: false, grantEndsAt: null });
        return json(response, 404, { title: 'This invite code does not exist.', status: 404 });
      });
      return;
    }
    if (url.pathname === '/api/v1/me/recommendations') {
      return json(response, 200, {
        results: user.favorites.size === 0 && !user.taste ? [] : [{
          score: 0.7, sharedNoteIds: ['coffee'], becauseOf: [{ id: 'tom-ford--oud-wood', name: 'Oud Wood' }],
          reasons: [
            ...(user.taste ? [{ code: 'liked_note', ids: user.taste.likedNotes.slice(0, 1), estimated: false }, { code: 'matches_strength', ids: ['strong'], estimated: true }] : []),
            { code: 'shared_notes', ids: ['coffee'], estimated: false },
            { code: 'similar_to_favorite', ids: ['tom-ford--oud-wood'], estimated: false },
          ],
          fragrance: fragrances['evil--xss'],
        }],
      });
    }
    if (url.pathname === '/api/v1/me/taste/quiz' && request.method === 'POST') {
      return readJson((body) => {
        const a = body.answers;
        if (!Array.isArray(a) || a.length !== 5) return json(response, 400, { title: 'Five answers are needed.', status: 400 });
        const woody = String(a[2]).includes('woody');
        json(response, 200, { likedNotes: woody ? ['cedarwood'] : ['rose'], avoidedNotes: a[3] === 'none' ? [] : ['vanilla'], likedFamilies: woody ? ['woody'] : ['floral'], strength: a[4], seasons: a[1] === 'any' ? [] : [a[1]] });
      });
    }
    if (url.pathname === '/api/v1/me/taste') {
      if (request.method === 'GET') return json(response, 200, { profile: user.taste ? { ...user.taste, quizAnswers: [], updatedAt: '2026-12-18T00:00:00Z' } : null, canSave: !!user.plan });
      if (request.method === 'DELETE') { sessions.get(user.id).taste = undefined; response.writeHead(204).end(); return; }
      if (request.method === 'PUT') {
        if (!user.plan) return json(response, 403, { title: 'A paid plan is needed to save a taste profile.', status: 403, code: 'plan_required' });
        return readJson((body) => { sessions.get(user.id).taste = { likedNotes: body.likedNotes ?? [], avoidedNotes: body.avoidedNotes ?? [], likedFamilies: body.likedFamilies ?? [], strength: body.strength ?? null, seasons: body.seasons ?? [] }; json(response, 200, { ...sessions.get(user.id).taste, quizAnswers: [], updatedAt: '2026-12-18T00:00:00Z' }); });
      }
    }
    if (url.pathname === '/api/v1/me/usage') {
      return json(response, 200, { plan: 'free', dailyLimit: 3, usedToday: 1, monthlyLimit: 15, usedThisMonth: 4, favoritesLimit: 5, favoritesCount: user.favorites.size });
    }
    if (url.pathname === '/api/v1/me/export') {
      return json(response, 200, { account: { profile: { email: `${user.id}@example.test` } } }, { 'Content-Disposition': 'attachment; filename="scentia-my-data.json"' });
    }
    if (url.pathname === '/api/v1/me/favorites' && request.method === 'GET') {
      return json(response, 200, { items: [...user.favorites].map(summary), limit: 5 });
    }
    const fav = /^\/api\/v1\/me\/favorites\/([a-z0-9-]+)$/.exec(url.pathname);
    if (fav && request.method === 'PUT') {
      if (!fragrances[fav[1]]) return json(response, 404, { title: 'Not Found' });
      if (fav[1] === 'evil--xss' && user.favorites.size >= 1) return json(response, 409, { title: 'limit' });
      user.favorites.add(fav[1]);
      response.writeHead(204).end();
      return;
    }
    if (fav && request.method === 'DELETE') {
      user.favorites.delete(fav[1]);
      response.writeHead(204).end();
      return;
    }
    if (url.pathname === '/api/v1/me/history' && request.method === 'GET') return json(response, 200, { items: user.history });
    if (url.pathname === '/api/v1/me/history' && request.method === 'DELETE') {
      user.history.length = 0;
      response.writeHead(204).end();
      return;
    }
    const entry = /^\/api\/v1\/me\/history\/([\w-]+)$/.exec(url.pathname);
    if (entry && request.method === 'DELETE') {
      const i = user.history.findIndex((h) => h.id === entry[1]);
      if (i >= 0) user.history.splice(i, 1);
      response.writeHead(i >= 0 ? 204 : 404).end();
      return;
    }
    return json(response, 404, { title: 'Not Found' });
  }
  if (url.pathname.startsWith('/api/v1/admin/')) {
    if (!user) return json(response, 401, { title: 'Unauthorized', status: 401 });
    if (!user.id.startsWith('admin')) return json(response, 403, { title: 'Forbidden', status: 403 });
    const page = (items) => ({ items, page: 1, pageSize: 25, total: items.length });
    if (url.pathname === '/api/v1/admin/whoami') { response.writeHead(204).end(); return; }
    if (url.pathname === '/api/v1/admin/dashboard') {
      return json(response, 200, {
        users: { total: 12, confirmed: 10, locked: 1 }, fragrances: { published: 40, hidden: 2 },
        subscriptions: [{ plan: 'premium', status: 'active', count: 3 }], runningInviteGrants: 4,
        health: ['admin', 'billing', 'catalog', 'identity', 'library', 'referrals'].map((module) => ({ module, databaseReachable: true, pendingMigrations: 0 })),
        healthy: true, version: '0.1.0', serverTime: '2026-12-10T12:00:00Z',
      });
    }
    if (url.pathname === '/api/v1/admin/fragrances' && request.method === 'GET') {
      return json(response, 200, page(Object.values(fragrances).map((f) => ({ id: f.id, name: f.name, house: f.house, status: adminHidden.has(f.id) ? 'hidden' : 'published', updatedAt: '2026-12-10T10:00:00Z' }))));
    }
    const adminFragrance = /^\/api\/v1\/admin\/fragrances\/([a-z0-9-]+)(\/hide|\/unhide)?$/.exec(url.pathname);
    if (adminFragrance) {
      const f = fragrances[adminFragrance[1]];
      if (!f) return json(response, 404, { title: 'Not Found' });
      if (adminFragrance[2]) { if (adminFragrance[2] === '/hide') adminHidden.add(f.id);
        else adminHidden.delete(f.id); response.writeHead(204).end(); return; }
      if (request.method === 'PUT') {
        let body = '';
        request.on('data', (c) => (body += c));
        request.on('end', () => {
          const edit = JSON.parse(body || '{}');
          if (!String(edit.name ?? '').trim()) return json(response, 400, { title: 'The changes are not valid.', errors: ['name is required.'] });
          // The shared fixture is not changed, so other tests keep seeing the same names.
          return json(response, 200, { changed: ['name'] });
        });
        return;
      }
      return json(response, 200, { id: f.id, name: f.name, house: f.house, year: f.year, concentration: f.concentration, gender: f.gender, category: f.category, family: f.family, description: f.description, status: adminHidden.has(f.id) ? 'hidden' : 'published', updatedAt: '2026-12-10T10:00:00Z', sources: ['scento'] });
    }
    const adminUser = { id: 'u-1', email: 'someone@example.test', displayName: 'Some One', emailConfirmed: true, locked: false, isAdmin: false, createdAt: '2026-12-01T10:00:00Z' };
    if (url.pathname === '/api/v1/admin/users') return json(response, 200, page([adminUser]));
    const userAction = /^\/api\/v1\/admin\/users\/([\w-]+)(\/lock|\/unlock|\/sign-out|\/reset-two-factor)?$/.exec(url.pathname);
    if (userAction && !userAction[2]) {
      return json(response, 200, { user: { ...adminUser, locked: adminLocked.has(userAction[1]) }, plan: { plan: 'free', status: 'none', endsAt: null }, referral: { redeemed: false, rewardPending: false, uses: 0, rewardDaysEarned: 0, grantEndsAt: null } });
    }
    if (userAction && request.method === 'POST') {
      let body = '';
      request.on('data', (c) => (body += c));
      request.on('end', () => {
        if (JSON.parse(body || '{}').password !== 'right-password') return json(response, 403, { title: 'The password is not correct.' });
        if (userAction[2] === '/lock') adminLocked.add(userAction[1]);
        if (userAction[2] === '/unlock') adminLocked.delete(userAction[1]);
        response.writeHead(204).end();
      });
      return;
    }
    if (url.pathname === '/api/v1/admin/moderation' && request.method === 'GET') {
      const view = ['reported', 'hidden'].includes(url.searchParams.get('view')) ? url.searchParams.get('view') : 'pending';
      const rows = community.reviews.filter((r) => (view === 'pending' ? r.status === 'pending' : view === 'hidden' ? r.status === 'hidden' : r.status === 'published' && community.reports.some((x) => x.target === r.id)))
        .map((r) => ({ kind: 'review', id: r.id, fragranceId: r.fragranceId, nickname: nicknameOf(r.userId), stars: null, text: r.text, status: r.status, reportCount: community.reports.filter((x) => x.target === r.id).length, createdAt: r.createdAt }));
      const held = view === 'pending' ? community.collections.filter((c) => c.held).map((c) => ({ kind: 'collection', id: c.id, fragranceId: '', nickname: nicknameOf(c.userId), stars: null, text: c.name, status: 'pending', reportCount: 0, createdAt: '2026-12-20T08:00:00Z' })) : [];
      return json(response, 200, page([...rows, ...held]));
    }
    const moderate = /^\/api\/v1\/admin\/moderation\/([0-9a-f-]{36})\/(approve|reject|hide|restore)$/.exec(url.pathname);
    if (moderate && request.method === 'POST') {
      return readJson((body) => {
        const held = community.collections.find((x) => x.id === moderate[1] && x.held);
        if (held) {
          held.held = false;
          if (moderate[2] === 'reject') { held.isPublic = false; held.reason = body.reason ?? null; }
          return response.writeHead(204).end();
        }
        const r = community.reviews.find((x) => x.id === moderate[1]);
        if (!r) return json(response, 404, { title: 'Not Found', status: 404 });
        if (['reject', 'hide'].includes(moderate[2]) && body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        r.status = { approve: 'published', reject: 'rejected', hide: 'hidden', restore: 'published' }[moderate[2]];
        r.reason = body.reason ?? null;
        response.writeHead(204).end();
      });
    }
    if (url.pathname === '/api/v1/admin/catalog-staging' && request.method === 'GET') {
      const status = ['approved', 'rejected'].includes(url.searchParams.get('status')) ? url.searchParams.get('status') : 'pending';
      return json(response, 200, page(staging.filter((r) => r.status === status)));
    }
    if (url.pathname === '/api/v1/admin/catalog-staging/import' && request.method === 'POST') {
      const chunks = [];
      request.on('data', (c) => chunks.push(c));
      return request.on('end', () => {
        const raw = Buffer.concat(chunks).toString('utf8');
        if (!raw.includes('name="password"\r\n\r\ncorrect horse battery staple')) return json(response, 403, { title: 'The password is not correct.', status: 403 });
        if (!/name="label"\r\n\r\n[a-z0-9][a-z0-9-]{0,27}\r\n/.test(raw)) return json(response, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { file: ['The label needs 1 to 28 lowercase letters, digits or dashes.'] } });
        const lines = (/filename="[^"]*"\r\nContent-Type: [^\r\n]*\r\n\r\n([\s\S]*?)\r\n--/.exec(raw)?.[1] ?? '').split(/\r?\n/).filter(Boolean);
        const header = (lines[0] ?? '').split(',');
        if (!header.includes('name') || !header.includes('brand')) return json(response, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { file: ['The first line must name the columns: name and brand, and optionally year, licence, author, sourceUrl, photoUrl.'] } });
        const issues = [];
        let added = 0;
        lines.slice(1).forEach((line, i) => {
          const cells = line.split(',');
          if (/^\s*[=+\-@]/.test(cells[0])) return issues.push({ line: i + 2, reason: 'formula' });
          added += 1;
          staging.push({ id: `st-csv-${staging.length}`, name: cells[0], brand: cells[1], year: null, source: 'csv:shop-one', sourceId: `c${staging.length}`, licence: cells[2] || 'CC0', author: '', retrievedAt: '2026-12-20T03:00:00Z', status: 'pending', photo: null });
        });
        json(response, 200, { accepted: true, rows: lines.length - 1, added, duplicates: 0, blocked: 0, invalid: issues.length, issues });
      });
    }
    const stagingAction = /^\/api\/v1\/admin\/catalog-staging\/([\w-]+)\/(approve|reject)$/.exec(url.pathname);
    if (stagingAction && request.method === 'POST') {
      return readJson((body) => {
        const row = staging.find((r) => r.id === stagingAction[1]);
        if (!row) return json(response, 404, { title: 'Not Found', status: 404 });
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        row.status = stagingAction[2] === 'approve' ? 'approved' : 'rejected';
        response.writeHead(204).end();
      });
    }
    if (url.pathname === '/api/v1/admin/sellers' && request.method === 'GET') {
      return json(response, 200, shops.map((s) => ({ ...s, sourceType: 'admin', note: s.note ?? null, keepHistory: s.keepHistory ?? false, offers: priceRows.filter((o) => o.sellerId === s.id).length, createdAt: '2026-12-19T09:00:00Z' })));
    }
    if (url.pathname === '/api/v1/admin/sellers' && request.method === 'POST') {
      return readJson((body) => {
        if (!/^https:\/\//.test(body.siteUrl ?? '') || !body.name) return json(response, 400, { title: 'Invalid.', status: 400 });
        shops.push({ id: String(body.name).toLowerCase().replace(/[^a-z0-9]+/g, '-'), name: body.name, siteUrl: body.siteUrl, status: 'active', note: body.note ?? null, keepHistory: false });
        json(response, 200, { id: shops.at(-1).id });
      });
    }
    if (url.pathname === '/api/v1/admin/feeds' && request.method === 'GET') {
      return json(response, 200, shops.filter((s) => s.feedUrl).map((s) => ({ id: `feed-${s.id}`, sellerId: s.id, url: s.feedUrl, enabled: s.feedEnabled ?? true, lastRunAt: '2026-12-19T09:00:00Z', lastStatus: 'ok', runs: [{ at: '2026-12-19T09:00:00Z', status: 'ok', rows: 10, updated: 8, unmatched: 2, rejected: 0, held: 0, removed: 0 }] })));
    }
    const shopFeed = /^\/api\/v1\/admin\/sellers\/([a-z0-9-]+)\/feed$/.exec(url.pathname);
    if (shopFeed && request.method === 'PUT') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const shop = shops.find((s) => s.id === shopFeed[1]);
        if (!shop) return json(response, 404, { title: 'Not Found', status: 404 });
        if (body.url && !/^https:\/\//.test(body.url)) return json(response, 400, { title: 'Invalid.', status: 400 });
        shop.feedUrl = body.url || undefined;
        shop.feedEnabled = body.enabled;
        response.writeHead(204).end();
      });
    }
    if (url.pathname === '/api/v1/admin/invitations' && request.method === 'GET') return json(response, 200, invites);
    if (url.pathname === '/api/v1/admin/invitations' && request.method === 'POST') {
      return readJson((body) => {
        if (!(body.count >= 1 && body.count <= 50)) return json(response, 400, { title: 'Invalid.', status: 400, errors: { count: ['Use 1 to 50 codes for 1 to 60 days.'] } });
        const codes = Array.from({ length: body.count }, (_, i) => `ABCDE-FGHJ${i % 10}`);
        for (const c of codes) invites.push({ id: c, note: body.note ?? null, createdAt: '2026-12-20T09:00:00Z', expiresAt: '2027-01-20T09:00:00Z', usedAt: null });
        json(response, 200, { codes, expiresAt: '2027-01-20T09:00:00Z' });
      });
    }
    if (url.pathname === '/api/v1/admin/matches' && request.method === 'GET') {
      const status = url.searchParams.get('status');
      return json(response, 200, matchQueue.filter((m) => !status || m.status === status));
    }
    const matchAct = /^\/api\/v1\/admin\/matches\/([0-9a-f-]{36})\/(confirm|reject|reopen)$/.exec(url.pathname);
    if (matchAct && request.method === 'POST') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const row = matchQueue.find((m) => m.id === matchAct[1]);
        if (!row) return json(response, 404, { title: 'Not Found', status: 404 });
        if (row.status !== 'pending') return json(response, 409, { title: 'That change is not allowed for this row.', status: 409 });
        if (matchAct[2] === 'confirm') {
          if (!row.candidates.some((c) => c.variantId === body.variantId)) return json(response, 400, { title: 'That choice is not valid for this row.', status: 400 });
          matchRules.push({ id: `rule-${matchRules.length + 1}`.padEnd(36, '0').replace(/[^0-9a-f-]/g, '0'), sellerId: row.sellerId, feedBrand: row.feedBrand, feedName: row.feedName, sizeMl: row.sizeMl, variantId: body.variantId, label: row.candidates.find((c) => c.variantId === body.variantId).label, createdAt: new Date().toISOString() });
          row.status = 'confirmed';
        } else row.status = 'rejected';
        response.writeHead(204).end();
      });
    }
    if (url.pathname === '/api/v1/admin/feed-matches' && request.method === 'GET') return json(response, 200, matchRules);
    const ruleRevoke = /^\/api\/v1\/admin\/feed-matches\/([\w-]+)$/.exec(url.pathname);
    if (ruleRevoke && request.method === 'DELETE') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const i = matchRules.findIndex((r) => r.id === ruleRevoke[1]);
        if (i < 0) return json(response, 404, { title: 'Not Found', status: 404 });
        matchRules.splice(i, 1);
        response.writeHead(204).end();
      });
    }
    const shopHistory = /^\/api\/v1\/admin\/sellers\/([a-z0-9-]+)\/history$/.exec(url.pathname);
    if (shopHistory && request.method === 'PUT') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const shop = shops.find((s) => s.id === shopHistory[1]);
        if (!shop) return json(response, 404, { title: 'Not Found', status: 404 });
        if (body.keep && !shop.note) return json(response, 400, { title: 'Invalid.', status: 400 });
        shop.keepHistory = body.keep;
        response.writeHead(204).end();
      });
    }
    const shopNote = /^\/api\/v1\/admin\/sellers\/([a-z0-9-]+)\/note$/.exec(url.pathname);
    if (shopNote && request.method === 'PUT') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const shop = shops.find((s) => s.id === shopNote[1]);
        if (!shop) return json(response, 404, { title: 'Not Found', status: 404 });
        const note = (body.note ?? '').trim();
        if (note.length > 300) return json(response, 400, { title: 'Invalid.', status: 400 });
        if (!note && shop.keepHistory) return json(response, 409, { title: 'That change is not allowed for this row.', status: 409 });
        shop.note = note || null;
        response.writeHead(204).end();
      });
    }
    const pointList = /^\/api\/v1\/admin\/fragrances\/([a-z0-9-]+)\/price-points$/.exec(url.pathname);
    if (pointList && request.method === 'GET') return json(response, 200, pricePoints.filter((p) => p.fragranceId === pointList[1]));
    const pointRetract = /^\/api\/v1\/admin\/offers\/points\/(\d+)\/retract$/.exec(url.pathname);
    if (pointRetract && request.method === 'POST') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const point = pricePoints.find((p) => p.id === Number(pointRetract[1]));
        if (!point) return json(response, 404, { title: 'Not Found', status: 404 });
        point.retracted = true;
        response.writeHead(204).end();
      });
    }
    const shopStatus = /^\/api\/v1\/admin\/sellers\/([a-z0-9-]+)\/status$/.exec(url.pathname);
    if (shopStatus && request.method === 'POST') {
      return readJson((body) => {
        if (body.password !== 'correct horse battery staple') return json(response, 403, { title: 'The password is not correct.', status: 403 });
        const shop = shops.find((s) => s.id === shopStatus[1]);
        if (!shop) return json(response, 404, { title: 'Not Found', status: 404 });
        shop.status = body.status;
        response.writeHead(204).end();
      });
    }
    const adminOffers = /^\/api\/v1\/admin\/fragrances\/([a-z0-9-]+)\/offers$/.exec(url.pathname);
    if (adminOffers && request.method === 'GET') {
      if (!fragrances[adminOffers[1]]) return json(response, 404, { title: 'Not Found', status: 404 });
      return json(response, 200, {
        variants: [{ id: `${adminOffers[1]}--edp`, concentration: 'EDP', edition: null }],
        offers: priceRows.filter((o) => o.fragranceId === adminOffers[1]).map((o) => ({ id: o.id, variantId: `${o.fragranceId}--edp`, sellerId: o.sellerId, seller: shops.find((s) => s.id === o.sellerId).name, url: o.url, price: o.price, currency: 'TRY', sizeMl: o.sizeMl, source: 'admin', sponsored: o.sponsored, inStock: null, checkedAt: o.checkedAt, freshness: o.fresh })),
      });
    }
    if (url.pathname === '/api/v1/admin/offers' && request.method === 'PUT') {
      return readJson((body) => {
        const shop = shops.find((s) => s.id === body.sellerId);
        const host = shop ? new URL(shop.siteUrl).host : '';
        if (!shop || !String(body.url).startsWith(`https://${host}`) || !(body.price >= 50)) return json(response, 400, { title: 'Invalid.', status: 400 });
        priceRows.push({ id: `o${priceRows.length + 1}`, fragranceId: String(body.variantId).split('--edp')[0], sellerId: shop.id, url: body.url, price: body.price, sizeMl: body.sizeMl, fresh: 'fresh', checkedAt: new Date().toISOString(), sponsored: false });
        json(response, 200, { id: priceRows.at(-1).id });
      });
    }
    const removeOffer = /^\/api\/v1\/admin\/offers\/([\w-]+)$/.exec(url.pathname);
    if (removeOffer && request.method === 'DELETE') {
      const i = priceRows.findIndex((o) => o.id === removeOffer[1]);
      if (i < 0) return json(response, 404, { title: 'Not Found', status: 404 });
      priceRows.splice(i, 1);
      return response.writeHead(204).end();
    }
    if (url.pathname === '/api/v1/admin/audit') {
      return json(response, 200, page([{ id: 'a-1', at: '2026-12-10T11:00:00Z', adminId: 'admin-1', action: 'catalog.hide', targetType: 'fragrance', targetId: 'evil--xss', detail: null }]));
    }
    return json(response, 404, { title: 'Not Found' });
  }
  if (url.pathname.startsWith('/api/v1/billing/')) {
    if (!user) return json(response, 401, { title: 'Unauthorized', status: 401 });
    if (url.pathname === '/api/v1/billing/checkout' && request.method === 'POST') {
      return json(response, 200, { url: 'http://localhost:8080/fake-checkout' });
    }
    if (url.pathname === '/api/v1/billing/portal' && request.method === 'POST') {
      return user.plan ? json(response, 200, { url: 'http://localhost:8080/fake-portal' }) : json(response, 409, { title: 'no billing account' });
    }
    return json(response, 404, { title: 'Not Found' });
  }
  if (url.pathname === '/fake-checkout' || url.pathname === '/fake-portal') return json(response, 200, { ok: true });
  if (url.pathname === '/api/v1/notes') {
    return json(response, 200, {
      families: vocabulary.families.map((f) => ({ id: f.id, name: f[lang] })),
      notes: vocabulary.notes.map((n) => ({ id: n.id, family: n.family, name: n[lang] })),
    });
  }
  if (url.pathname === '/api/v1/fragrances/search') {
    const ids = (url.searchParams.get('notes') ?? '').split(',').filter(Boolean);
    const known = new Set(vocabulary.notes.map((n) => n.id));
    if (ids.length === 0 || ids.length > 4 || ids.some((id) => !known.has(id))) {
      return json(response, 400, { title: 'One or more validation errors occurred.', errors: { notes: ['Pick 1 to 4 notes.'] } });
    }
    const avoid = (url.searchParams.get('avoid') ?? '').split(',').filter(Boolean);
    if (avoid.length > 10 || avoid.some((id) => !known.has(id) || ids.includes(id))) {
      return json(response, 400, { title: 'One or more validation errors occurred.', errors: { avoid: ['Invalid.'] } });
    }
    if (!['', 'light', 'moderate', 'strong'].includes(url.searchParams.get('intensity') ?? '')
      || !['', 'spring', 'summer', 'autumn', 'winter'].includes(url.searchParams.get('season') ?? '')) {
      return json(response, 400, { title: 'One or more validation errors occurred.', errors: { intensity: ['Invalid.'] } });
    }
    if (ids.includes('lavender')) return json(response, 429, { title: 'Too many requests' });
    if (ids.includes('basil')) return json(response, 429, { title: 'limit', reason: 'daily', anonymous: false });
    if (ids.includes('sage')) return json(response, 429, { title: 'limit', reason: 'daily', anonymous: true });
    if (ids.includes('rosemary')) return json(response, 429, { title: 'limit', reason: 'visitor_monthly', anonymous: true });
    const results = ids.includes('oud')
      ? [{ score: 1, matchedNoteIds: ['oud'], fragrance: fragrances['tom-ford--oud-wood'], intensity: 'strong', seasonsEstimated: ['autumn', 'winter'] }]
      : ids.includes('coffee')
        ? [{ score: 0.5, matchedNoteIds: ['coffee'], fragrance: fragrances['evil--xss'], intensity: null, seasonsEstimated: [] }]
        : [];
    if (user && results.length > 0) {
      user.history.unshift({
        id: `h-${user.history.length + 1}-${Date.now()}`, noteIds: ids, preference: 'both', createdAt: new Date().toISOString(),
        results: results.map((r) => ({ id: r.fragrance.id, name: r.fragrance.name, house: r.fragrance.house })),
      });
    }
    return json(response, 200, { results, enriched: false, quota: { anonymous: !user, remainingToday: user ? 1 : 2, remainingThisMonth: user ? 10 : 2 } });
  }
  const catalogItem = (f) => ({ id: f.id, name: f.name, brand: f.house, brandSlug: f.id.split('--')[0], year: f.year, family: f.family, gender: f.gender, reviewed: f.id !== 'evil--xss' });
  if (url.pathname === '/api/v1/catalog/search') {
    const q = (url.searchParams.get('q') ?? '').toLowerCase();
    const brand = url.searchParams.get('brand');
    const items = Object.values(fragrances).filter((f) => (!q || f.name.toLowerCase().includes(q) || f.house.toLowerCase().includes(q)) && (!brand || f.id.startsWith(`${brand}--`))).map(catalogItem);
    return json(response, 200, { items, page: Number(url.searchParams.get('page') ?? 1), pageSize: 24, total: items.length });
  }
  if (url.pathname === '/api/v1/catalog/ask') {
    const q = (url.searchParams.get('q') ?? '').toLowerCase();
    const understood = [];
    const unknown = [];
    const skipped = (url.searchParams.get('skip') ?? '').split(',');
    if (q.includes('oud') || q.includes('ud')) understood.push({ kind: 'note', value: 'oud', label: url.searchParams.get('lang') === 'tr' ? 'Ud' : 'Oud', negated: false, key: 'note:oud' });
    if (q.includes('without vanilla') || q.includes('vanilya olmasın')) understood.push({ kind: 'note', value: 'vanilla', label: url.searchParams.get('lang') === 'tr' ? 'Vanilya' : 'Vanilla', negated: true, key: '-note:vanilla' });
    if (q.includes('summer') || q.includes('yaz')) understood.push({ kind: 'season', value: 'summer', label: 'summer', negated: false, key: 'season:summer' });
    if (q.includes('xyzzy')) unknown.push('xyzzy');
    for (let i = understood.length - 1; i >= 0; i--) if (skipped.includes(understood[i].key)) understood.splice(i, 1);
    const hasNote = understood.some((p) => p.kind === 'note' && !p.negated);
    const results = hasNote ? Object.values(fragrances).filter((f) => f.id === 'tom-ford--oud-wood').map((f) => ({ score: 5, matchedNoteIds: ['oud'], intensity: null, seasonsEstimated: [], fragrance: { id: f.id, name: f.name, house: f.house } })) : [];
    const level = understood.length === 0 ? 'none' : !hasNote ? 'needs_note' : unknown.length ? 'partial' : 'all';
    const suggestions = level === 'needs_note' ? [{ id: 'bergamot', name: 'Bergamot' }, { id: 'lemon', name: 'Lemon' }] : [];
    return json(response, 200, { understood, unknown, level, results, suggestions });
  }
  if (url.pathname === '/api/v1/catalog/sitemap') return json(response, 200, { fragrances: Object.keys(fragrances).filter((id) => id !== 'evil--xss').map((id) => ({ id, updatedAt: '2026-12-18T10:00:00Z' })), brands: ['tom-ford'] });
  if (url.pathname === '/api/v1/catalog/brands') {
    const slugs = [...new Set(Object.values(fragrances).map((f) => f.id.split('--')[0]))];
    return json(response, 200, { brands: slugs.map((slug) => ({ slug, name: Object.values(fragrances).find((f) => f.id.startsWith(`${slug}--`)).house, fragrances: 1 })) });
  }
  const catalogBrand = /^\/api\/v1\/catalog\/brands\/([a-z0-9-]+)$/.exec(url.pathname);
  if (catalogBrand) {
    const list = Object.values(fragrances).filter((f) => f.id.startsWith(`${catalogBrand[1]}--`));
    if (list.length === 0) return json(response, 404, { title: 'Not Found', status: 404 });
    return json(response, 200, { brand: { slug: catalogBrand[1], name: list[0].house, fragrances: list.length }, fragrances: { items: list.map(catalogItem), page: 1, pageSize: 24, total: list.length } });
  }
  if (url.pathname === '/api/v1/fragrances/ids') return json(response, 200, { ids: Object.keys(fragrances) });
  const similar = /^\/api\/v1\/fragrances\/([a-z0-9-]+)\/similar$/.exec(url.pathname);
  if (similar) {
    if (!fragrances[similar[1]]) return json(response, 404, { title: 'Not Found', status: 404 });
    return json(response, 200, {
      results: similar[1] === 'tom-ford--oud-wood' ? [{ score: 0.6, sharedNoteIds: ['oud'], fragrance: fragrances['evil--xss'] }] : [],
    });
  }
  const match = /^\/api\/v1\/fragrances\/([a-z0-9-]+)$/.exec(url.pathname);
  if (match && fragrances[match[1]]) return json(response, 200, fragrances[match[1]]);
  return json(response, 404, { title: 'Not Found', status: 404 });
}).listen(8080, '127.0.0.1');
