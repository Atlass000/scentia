// Fixtures here are SYNTHETIC: written from the providers' documentation because this
// environment cannot reach them. The contract tests (backend/test/contract) run
// against the real services in CI and record real responses to replace these.
import { extractAll, extractFragrance } from './extract';
import { parseBody, requestJson } from './http';
import { scentoAdapter } from './scento';
import { perfumePicksAdapter } from './perfumePicks';

const noSleep = async () => {};

type FakeResponse = { status?: number; body: unknown; headers?: Record<string, string>; raw?: string };

function fakeFetch(routes: (url: string, init?: RequestInit) => FakeResponse) {
  const calls: { url: string; init?: RequestInit }[] = [];
  const impl = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    calls.push({ url, init });
    const r = routes(url, init);
    const text = r.raw ?? (r.body === undefined ? '' : JSON.stringify(r.body));
    return new Response(text, { status: r.status ?? 200, headers: { 'content-type': 'application/json', ...(r.headers ?? {}) } });
  }) as typeof fetch;
  return { impl, calls };
}

describe('extract', () => {
  test('reads common field spellings', () => {
    const e = extractFragrance({
      slug: 'tom-ford-oud-wood', name: 'Oud Wood', brand: { name: 'Tom Ford' }, release_year: '2007',
      pyramid: { top: [{ name: 'Rosewood' }], middle: ['Oud'], base: 'Tonka Bean, Vanilla' },
      gender: 'Unisex', perfumer: 'Richard Herpin',
    });
    expect(e).toEqual(expect.objectContaining({
      sourceId: 'tom-ford-oud-wood', name: 'Oud Wood', house: 'Tom Ford', year: 2007, gender: 'unisex',
      perfumers: ['Richard Herpin'],
      notes: { top: ['Rosewood'], heart: ['Oud'], base: ['Tonka Bean', 'Vanilla'], untiered: [] },
    }));
  });

  test('skips objects without a name or house', () => {
    expect(extractFragrance({ name: 'Rose' })).toBeNull();
    expect(extractAll({ detail: { materials: [{ name: 'Rose' }, { name: 'Oud' }] } })).toEqual([]);
  });

  test('finds fragrances nested anywhere and ignores implausible years', () => {
    const found = extractAll({ detail: { matches: [{ name: 'A', house: 'H', year: 12 }, { name: 'B', house: 'H' }] } });
    expect(found.map((f) => f.name)).toEqual(['A', 'B']);
    expect(found[0].year).toBeUndefined();
  });
});

describe('http', () => {
  test('parses SSE-wrapped JSON (MCP over HTTP)', () => {
    expect(parseBody('event: message\ndata: {"result":1}\n\n', 'text/event-stream')).toEqual({ result: 1 });
  });

  test('retries on 503 then succeeds', async () => {
    let n = 0;
    const { impl } = fakeFetch(() => (++n === 1 ? { status: 503, body: {} } : { body: { ok: true } }));
    const { body } = await requestJson('https://example.test/x', {}, { fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 });
    expect(body).toEqual({ ok: true });
    expect(n).toBe(2);
  });

  test('does not retry on 400', async () => {
    let n = 0;
    const { impl } = fakeFetch(() => { n++; return { status: 400, body: { error: { code: 'bad', message: 'bad' } } }; });
    await expect(requestJson('https://example.test/y', {}, { fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 })).rejects.toThrow(/400/);
    expect(n).toBe(1);
  });
});

describe('scentoAdapter', () => {
  const portrait = {
    folio: 'perfume-portrait', lede: 'Oud Wood by Tom Ford…', cite: 'Scento',
    scento_page: { label: 'Oud Wood', url: 'https://www.scento.com/perfumes/tom-ford-oud-wood' },
    detail: { name: 'Oud Wood', house: 'Tom Ford', year: 2007, pyramid: { top: ['Rosewood', 'Cardamom'], heart: ['Oud'], base: ['Vanilla'] } },
    continuation: null,
  };

  test('searchByNotes sends at most 4 materials and completes missing pyramids from the portrait', async () => {
    const { impl, calls } = fakeFetch((url) => {
      if (url.includes('/materials/match')) {
        return { body: { folio: 'match', detail: { matches: [{ name: 'Oud Wood', house: 'Tom Ford', slug: 'tom-ford-oud-wood' }] }, continuation: null } };
      }
      return { body: portrait };
    });
    const adapter = scentoAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 });
    const res = await adapter.searchByNotes(['Rose', 'Oud', 'Vanilla', 'Amber', 'Musk'], 5);

    const matchUrl = new URL(calls[0].url);
    expect(matchUrl.pathname).toBe('/api/perfume/v1/materials/match');
    expect(matchUrl.searchParams.get('materials')).toBe('Rose,Oud,Vanilla,Amber');
    expect(res).toHaveLength(1);
    expect(res[0]).toEqual(expect.objectContaining({
      source: 'scento', sourceId: 'tom-ford-oud-wood', name: 'Oud Wood', house: 'Tom Ford', year: 2007,
      url: 'https://www.scento.com/perfumes/tom-ford-oud-wood',
    }));
    expect(res[0].notes.top).toEqual(['Rosewood', 'Cardamom']);
  });

  test('get returns null for an unknown perfume', async () => {
    const { impl } = fakeFetch(() => ({ status: 404, body: { error: { code: 'not_found', message: 'x' } } }));
    expect(await scentoAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).get('nope')).toBeNull();
  });

  test('sends an identifying User-Agent', async () => {
    const { impl, calls } = fakeFetch(() => ({ body: portrait }));
    await scentoAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).get('tom-ford-oud-wood');
    expect((calls[0].init?.headers as Record<string, string>)['User-Agent']).toMatch(/ScentiaBot/);
  });
});

describe('perfumePicksAdapter', () => {
  function mcpServer(toolResult: unknown) {
    return fakeFetch((_url, init): FakeResponse => {
      const msg = JSON.parse(String(init?.body));
      if (msg.method === 'initialize') {
        return { body: { jsonrpc: '2.0', id: msg.id, result: { protocolVersion: '2025-03-26', capabilities: {} } }, headers: { 'mcp-session-id': 'sess-1' } };
      }
      if (msg.method === 'notifications/initialized') return { status: 202, body: undefined };
      return {
        raw: `event: message\ndata: ${JSON.stringify({ jsonrpc: '2.0', id: msg.id, result: toolResult })}\n\n`,
        body: null,
        headers: { 'content-type': 'text/event-stream' },
      };
    });
  }

  test('initializes a session, then calls search_fragrances and reads JSON text content', async () => {
    const { impl, calls } = mcpServer({
      content: [{ type: 'text', text: JSON.stringify({ results: [{ id: 'pp-42', name: 'Oud Wood', brand: 'Tom Ford', notes: { top: ['Cardamom'], heart: ['Oud'], base: ['Amber'] } }] }) }],
    });
    const res = await perfumePicksAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).searchByNotes(['Oud', 'Amber'], 5);

    const methods = calls.map((c) => JSON.parse(String(c.init?.body)).method);
    expect(methods).toEqual(['initialize', 'notifications/initialized', 'tools/call']);
    const toolCall = JSON.parse(String(calls[2].init?.body));
    expect(toolCall.params).toEqual({ name: 'search_fragrances', arguments: { query: 'Oud Amber', limit: 5 } });
    expect((calls[2].init?.headers as Record<string, string>)['Mcp-Session-Id']).toBe('sess-1');
    expect(res).toEqual([expect.objectContaining({ source: 'perfumepicks', sourceId: 'pp-42', name: 'Oud Wood', house: 'Tom Ford' })]);
  });

  test('prose-only answers yield no records (nothing is guessed)', async () => {
    const { impl } = mcpServer({ content: [{ type: 'text', text: 'Oud Wood by Tom Ford is a smoky woody fragrance.' }] });
    expect(await perfumePicksAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).searchByName('oud wood', 5)).toEqual([]);
  });

  test('get_fragrance is called with slug_or_name (as published in tools/list)', async () => {
    const { impl, calls } = mcpServer({ content: [{ type: 'text', text: JSON.stringify({ slug: 'tom-ford-oud-wood', name: 'Oud Wood', brand: 'Tom Ford', notes: { base: ['Amber'] } }) }] });
    const r = await perfumePicksAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).get('tom-ford-oud-wood');
    expect(JSON.parse(String(calls[2].init?.body)).params).toEqual({ name: 'get_fragrance', arguments: { slug_or_name: 'tom-ford-oud-wood' } });
    expect(r?.sourceId).toBe('tom-ford-oud-wood');
  });

  test('tool errors yield no records', async () => {
    const { impl } = mcpServer({ isError: true, content: [{ type: 'text', text: 'boom' }] });
    expect(await perfumePicksAdapter({ fetchImpl: impl, sleep: noSleep, minIntervalMs: 0 }).get('x')).toBeNull();
  });
});
