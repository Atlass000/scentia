// Catalog data model. See docs/DATABASE_SCHEMA.md.

export type SourceId = 'scento' | 'perfumepicks' | 'submission' | 'admin';

/** Where one catalog record's data came from. Shown to users as attribution. */
export interface SourceRef {
  source: SourceId;
  sourceId: string;
  url?: string;
  attribution: string;
  license: string;
  fetchedAt: string; // ISO timestamp
}

export interface NotePyramid<T = string> {
  top: T[];
  heart: T[];
  base: T[];
  /** Notes the source lists without a tier. */
  untiered: T[];
}

/** A fragrance exactly as one source describes it, before normalization. */
export interface RawFragrance {
  source: SourceId;
  sourceId: string;
  url?: string;
  name: string;
  house: string;
  year?: number;
  concentration?: string;
  gender?: 'feminine' | 'masculine' | 'unisex';
  category?: 'niche' | 'designer';
  family?: string;
  perfumers?: string[];
  notes: NotePyramid;
  accords?: { name: string; strength?: number }[];
  description?: string;
}

/** A normalized record in the `catalog` collection (timestamps are added on write). */
export interface CatalogFragrance {
  id: string;
  name: string;
  house: string;
  year?: number;
  concentration?: string;
  gender?: 'feminine' | 'masculine' | 'unisex';
  category?: 'niche' | 'designer';
  family?: string;
  perfumers: string[];
  /** Note ids from notes.json, per tier. */
  notes: NotePyramid;
  /** All note ids in pyramid order, de-duplicated — used for array-contains-any queries. */
  noteIds: string[];
  /** Note names a source gave that our vocabulary does not know yet. */
  unmappedNotes: string[];
  accords: { name: string; strength?: number }[];
  /** Only ever the source's own text; never generated. */
  description?: string;
  sources: SourceRef[];
  status: 'published' | 'hidden';
  saveCount: number;
}

export const SOURCE_TERMS: Record<SourceId, { attribution: string; license: string }> = {
  scento: { attribution: 'Data: Scento (scento.com)', license: 'Scento terms of service — Perfume API' },
  perfumepicks: {
    attribution: 'Source: Perfume Picks — Fragrance DNA & Collection Journal (perfumepicks.app)',
    license: 'Quoted with attribution (perfumepicks.app); commercial permission requested',
  },
  submission: { attribution: 'Suggested by the Scentia community', license: 'Scentia user contribution' },
  admin: { attribution: 'Added by the Scentia team', license: 'Scentia' },
};
