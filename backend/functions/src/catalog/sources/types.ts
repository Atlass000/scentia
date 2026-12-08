import { RawFragrance, SourceId } from '../types';
import { HttpOptions } from './http';

/** One external fragrance data source. Every method is read-only and rate-limited. */
export interface SourceAdapter {
  id: SourceId;
  /** Fragrances containing these note names (source's own matching). */
  searchByNotes(notes: string[], limit: number): Promise<RawFragrance[]>;
  /** Fragrances whose name or house matches the query. */
  searchByName(query: string, limit: number): Promise<RawFragrance[]>;
  /** Full record for one fragrance, or null if the source no longer has it. */
  get(sourceId: string): Promise<RawFragrance | null>;
}

export type AdapterOptions = HttpOptions;
