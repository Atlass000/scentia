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

/** Tool names as documented in the server's README; verified by the contract test (tools/list). */
export const PP_TOOLS = { search: 'search_fragrances', get: 'get_fragrance' } as const;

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

  return {
    id: 'perfumepicks',

    async searchByNotes(notes, limit) {
      if (!notes.length) return [];
      return collect(await client.callTool(PP_TOOLS.search, { query: notes.join(' '), limit })).slice(0, limit);
    },

    async searchByName(query, limit) {
      if (!query.trim()) return [];
      return collect(await client.callTool(PP_TOOLS.search, { query: query.trim(), limit })).slice(0, limit);
    },

    async get(sourceId) {
      return collect(await client.callTool(PP_TOOLS.get, { id: sourceId }))[0] ?? null;
    },
  };
}
