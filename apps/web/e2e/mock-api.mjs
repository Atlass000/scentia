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

const json = (response, status, body, extra = {}) => {
  response.writeHead(status, { 'Content-Type': 'application/json', ...extra });
  response.end(JSON.stringify(body));
};

createServer((request, response) => {
  const url = new URL(request.url ?? '/', 'http://localhost');
  const lang = url.searchParams.get('lang') === 'tr' ? 'tr' : 'en';
  if (url.pathname === '/health') return json(response, 200, { status: 'ok' });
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
    const results = ids.includes('oud')
      ? [{ score: 1, matchedNoteIds: ['oud'], fragrance: fragrances['tom-ford--oud-wood'] }]
      : ids.includes('coffee')
        ? [{ score: 0.5, matchedNoteIds: ['coffee'], fragrance: fragrances['evil--xss'] }]
        : [];
    return json(response, 200, { results, enriched: false });
  }
  if (url.pathname === '/api/v1/fragrances/ids') return json(response, 200, { ids: Object.keys(fragrances) });
  const match = /^\/api\/v1\/fragrances\/([a-z0-9-]+)$/.exec(url.pathname);
  if (match && fragrances[match[1]]) return json(response, 200, fragrances[match[1]]);
  return json(response, 404, { title: 'Not Found', status: 404 });
}).listen(8080, '127.0.0.1');
