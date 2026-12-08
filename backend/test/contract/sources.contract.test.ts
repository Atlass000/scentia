/**
 * Contract tests: talk to the REAL Scento and Perfume Picks services.
 * Run with `npm run test:contract -w backend` (CI: .github/workflows/contract.yml).
 * Every response is saved under test/contract/__recorded__/ (uploaded as a CI
 * artifact) so the adapters and their unit-test fixtures can follow the real shapes.
 */
import { mkdirSync, writeFileSync } from 'fs';
import { resolve } from 'path';
import { scentoAdapter } from '../../functions/src/catalog/sources/scento';
import { perfumePicksAdapter, McpClient, PERFUME_PICKS_MCP, PP_TOOLS } from '../../functions/src/catalog/sources/perfumePicks';

const OUT = resolve(__dirname, '__recorded__');
mkdirSync(OUT, { recursive: true });
let n = 0;
const record = (prefix: string) => (url: string, body: unknown) => {
  writeFileSync(resolve(OUT, `${prefix}-${String(++n).padStart(2, '0')}.json`), JSON.stringify({ url, body }, null, 2));
};

describe('Scento (live)', () => {
  const scento = scentoAdapter({ record: record('scento') });

  test('note search returns real fragrances with name and house', async () => {
    const res = await scento.searchByNotes(['Rose', 'Oud'], 3);
    console.log('scento searchByNotes', JSON.stringify(res, null, 2));
    expect(res.length).toBeGreaterThan(0);
    for (const r of res) {
      expect(r.name).toBeTruthy();
      expect(r.house).toBeTruthy();
      expect(r.sourceId).toBeTruthy();
    }
  });

  test('a portrait has a note pyramid', async () => {
    const r = await scento.get('tom-ford-oud-wood');
    console.log('scento get', JSON.stringify(r, null, 2));
    expect(r).not.toBeNull();
    const total = r!.notes.top.length + r!.notes.heart.length + r!.notes.base.length + r!.notes.untiered.length;
    expect(total).toBeGreaterThan(0);
  });

  test('name search', async () => {
    const res = await scento.searchByName('Baccarat Rouge', 2);
    console.log('scento searchByName', JSON.stringify(res, null, 2));
    expect(res.length).toBeGreaterThan(0);
  });
});

describe('Perfume Picks (live)', () => {
  test('the documented tools exist (records tools/list)', async () => {
    const client = new McpClient(PERFUME_PICKS_MCP, { record: record('perfumepicks'), minIntervalMs: 1100 });
    const tools = (await client.request('tools/list')) as unknown as { tools?: { name: string }[] };
    const names = (tools?.tools ?? []).map((t) => t.name);
    console.log('perfumepicks tools', JSON.stringify(tools, null, 2));
    expect(names).toEqual(expect.arrayContaining([PP_TOOLS.search, PP_TOOLS.get]));
  });

  test('search returns fragrances with name and house', async () => {
    const pp = perfumePicksAdapter({ record: record('perfumepicks') });
    const res = await pp.searchByName('Oud Wood', 3);
    console.log('perfumepicks searchByName', JSON.stringify(res, null, 2));
    expect(res.length).toBeGreaterThan(0);
  });
});
