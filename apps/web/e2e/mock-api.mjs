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

const json = (response, status, body, extra = {}) => {
  response.writeHead(status, { 'Content-Type': 'application/json', ...extra });
  response.end(JSON.stringify(body));
};

createServer((request, response) => {
  const url = new URL(request.url ?? '/', 'http://localhost');
  const lang = url.searchParams.get('lang') === 'tr' ? 'tr' : 'en';
  if (url.pathname === '/health') return json(response, 200, { status: 'ok' });
  const user = userOf(request);
  if (url.pathname.startsWith('/api/v1/me')) {
    if (!user) return json(response, 401, { title: 'Unauthorized', status: 401 });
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
    if (ids.includes('lavender')) return json(response, 429, { title: 'Too many requests' });
    if (ids.includes('basil')) return json(response, 429, { title: 'limit', reason: 'daily', anonymous: false });
    if (ids.includes('sage')) return json(response, 429, { title: 'limit', reason: 'daily', anonymous: true });
    const results = ids.includes('oud')
      ? [{ score: 1, matchedNoteIds: ['oud'], fragrance: fragrances['tom-ford--oud-wood'] }]
      : ids.includes('coffee')
        ? [{ score: 0.5, matchedNoteIds: ['coffee'], fragrance: fragrances['evil--xss'] }]
        : [];
    if (user && results.length > 0) {
      user.history.unshift({
        id: `h-${user.history.length + 1}-${Date.now()}`, noteIds: ids, preference: 'both', createdAt: new Date().toISOString(),
        results: results.map((r) => ({ id: r.fragrance.id, name: r.fragrance.name, house: r.fragrance.house })),
      });
    }
    return json(response, 200, { results, enriched: false, quota: { anonymous: !user, remainingToday: user ? 1 : 2, remainingThisMonth: user ? 10 : null } });
  }
  if (url.pathname === '/api/v1/fragrances/ids') return json(response, 200, { ids: Object.keys(fragrances) });
  const match = /^\/api\/v1\/fragrances\/([a-z0-9-]+)$/.exec(url.pathname);
  if (match && fragrances[match[1]]) return json(response, 200, fragrances[match[1]]);
  return json(response, 404, { title: 'Not Found', status: 404 });
}).listen(8080, '127.0.0.1');
