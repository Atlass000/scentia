// Perfume Picks — MCP server (JSON-RPC over HTTP), 60 calls/minute.
// Terms (2026-11-25): "Quote freely with attribution". Commercial use is not
// addressed, so we use it only on demand, always with attribution, until the
// owners answer our permission request (docs/INTEGRATIONS.md).
import { RawFragrance } from '../types';
import { extractAll, ExtractedFragrance } from './extract';
import { HttpOptions, requestJson } from './http';
import { SourceAdapter } from './types';

export const PERFUME_PICKS_MCP = 'https://jdkwlwyysgofljkobpmr.supabase.co/functions/v1/mcp';
const PROTOCOL_VERSION = '2025-03-26';

/** Tool names and arguments as published by the server (tools/list, verified by the contract test 2026-11-25). */
export const PP_TOOLS = { search: 'search_fragrances', get: 'get_fragrance' } as const;
const PP_MAX_LIMIT = 10;
const PP_MAX_QUERY = 120;
/** get_fragrance calls per search used to fill missing pyramids (60 calls/minute budget). */
const PP_MAX_COMPLETIONS = 3;

interface JsonRpcResponse {
  result?: { content?: { type: string; text?: string }[]; structuredContent?: unknown; isError?: boolean };
  error?: { code: number; message: string };
}

/** Minimal MCP client: initialize once, then tools/call. */
export class McpClient {
  private sessionId?: string;
  private initialized = false;
  private nextId = 1;

  constructor(private endpoint: string, private http: HttpOptions) {}

  private async post(payload: object): Promise<{ body: unknown; headers: Headers }> {
    return requestJson(this.endpoint, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json, text/event-stream',
        'MCP-Protocol-Version': PROTOCOL_VERSION,
        ...(this.sessionId ? { 'Mcp-Session-Id': this.sessionId } : {}),
      },
      body: JSON.stringify(payload),
    }, this.http);
  }

  private async init(): Promise<void> {
    if (this.initialized) return;
    const { headers } = await this.post({
      jsonrpc: '2.0',
      id: this.nextId++,
      method: 'initialize',
      params: { protocolVersion: PROTOCOL_VERSION, capabilities: {}, clientInfo: { name: 'scentia', version: '1.0.0' } },
    });
    this.sessionId = headers.get('mcp-session-id') ?? undefined;
    await this.post({ jsonrpc: '2.0', method: 'notifications/initialized' });
    this.initialized = true;
  }

  async request(method: string, params: object = {}): Promise<JsonRpcResponse['result']> {
    await this.init();
    const { body } = await this.post({ jsonrpc: '2.0', id: this.nextId++, method, params });
    const rpc = (body ?? {}) as JsonRpcResponse;
    if (rpc.error) throw new Error(`MCP ${method} error ${rpc.error.code}: ${rpc.error.message}`);
    return rpc.result;
  }

  /** Calls a tool and returns its structured content, or the JSON found in its text content. */
  async callTool(name: string, args: object): Promise<unknown[]> {
    const result = await this.request('tools/call', { name, arguments: args });
    if (!result || result.isError) return [];
    const out: unknown[] = [];
    if (result.structuredContent !== undefined) out.push(result.structuredContent);
    for (const c of result.content ?? []) {
      if (c.type !== 'text' || !c.text) continue;
      try {
        out.push(JSON.parse(c.text));
      } catch {
        // Prose-only answers carry no reliable fields: ignored on purpose.
      }
    }
    return out;
  }
}

function toRaw(e: ExtractedFragrance): RawFragrance | null {
  if (!e.sourceId) return null;
  const raw: RawFragrance = { source: 'perfumepicks', sourceId: e.sourceId, name: e.name, house: e.house, notes: e.notes };
  for (const k of ['url', 'year', 'concentration', 'gender', 'family', 'perfumers', 'accords', 'description'] as const) {
    if (e[k] !== undefined) (raw as unknown as Record<string, unknown>)[k] = e[k];
  }
  return raw;
}

const collect = (payloads: unknown[]) =>
  payloads.flatMap((p) => extractAll(p)).map(toRaw).filter((r): r is RawFragrance => !!r);

export function perfumePicksAdapter(opts: HttpOptions = {}): SourceAdapter {
  // 60 calls/minute documented → keep at most one per 1.1 s.
  const client = new McpClient(PERFUME_PICKS_MCP, { minIntervalMs: 1100, ...opts });

  async function get(sourceId: string): Promise<RawFragrance | null> {
    return collect(await client.callTool(PP_TOOLS.get, { slug_or_name: sourceId.slice(0, 200) }))[0] ?? null;
  }

  async function search(query: string, limit: number): Promise<RawFragrance[]> {
    const list = collect(await client.callTool(PP_TOOLS.search, {
      query: query.slice(0, PP_MAX_QUERY),
      limit: Math.min(Math.max(limit, 1), PP_MAX_LIMIT),
    })).slice(0, limit);
    // Search hits sometimes come without a pyramid: fill a few from the detail record.
    let completions = 0;
    const out: RawFragrance[] = [];
    for (const r of list) {
      const empty = r.notes.top.length + r.notes.heart.length + r.notes.base.length + r.notes.untiered.length === 0;
      if (empty && completions < PP_MAX_COMPLETIONS) {
        completions++;
        out.push((await get(r.sourceId)) ?? r);
      } else {
        out.push(r);
      }
    }
    return out;
  }

  return {
    id: 'perfumepicks',
    // The search accepts note descriptions ("plum rose oud") as free text.
    searchByNotes: (notes, limit) => (notes.length ? search(notes.join(' '), limit) : Promise.resolve([])),
    searchByName: (query, limit) => (query.trim() ? search(query.trim(), limit) : Promise.resolve([])),
    get,
  };
}
