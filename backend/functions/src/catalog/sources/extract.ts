// Defensive extraction of fragrance records from source responses whose exact
// shape we do not control. Anything we cannot read with confidence is skipped:
// a missing field stays missing, it is never filled with a guess.
import { NotePyramid } from '../types';

export interface ExtractedFragrance {
  sourceId?: string;
  url?: string;
  name: string;
  house: string;
  year?: number;
  concentration?: string;
  gender?: 'feminine' | 'masculine' | 'unisex';
  family?: string;
  perfumers?: string[];
  notes: NotePyramid;
  accords?: { name: string; strength?: number }[];
  description?: string;
}

type Obj = Record<string, unknown>;
const isObj = (v: unknown): v is Obj => typeof v === 'object' && v !== null && !Array.isArray(v);
const str = (v: unknown): string | undefined => (typeof v === 'string' && v.trim() ? v.trim() : undefined);

function nameOf(v: unknown): string | undefined {
  if (typeof v === 'string') return str(v);
  if (isObj(v)) return str(v.name) ?? str(v.title) ?? str(v.label);
  return undefined;
}

function first(o: Obj, keys: string[]): unknown {
  for (const k of keys) if (o[k] !== undefined && o[k] !== null) return o[k];
  return undefined;
}

function noteList(v: unknown): string[] {
  if (typeof v === 'string') return v.split(/[,;]/).map((s) => s.trim()).filter(Boolean);
  if (Array.isArray(v)) return v.map(nameOf).filter((s): s is string => !!s);
  return [];
}

function pyramidOf(o: Obj): NotePyramid {
  const container = first(o, ['pyramid', 'notes', 'note_pyramid', 'notePyramid', 'composition']);
  const p = isObj(container) ? container : o;
  const pyramid: NotePyramid = {
    top: noteList(first(p, ['top', 'top_notes', 'topNotes', 'head'])),
    heart: noteList(first(p, ['heart', 'middle', 'heart_notes', 'heartNotes', 'middle_notes', 'middleNotes'])),
    base: noteList(first(p, ['base', 'base_notes', 'baseNotes', 'drydown'])),
    untiered: [],
  };
  if (Array.isArray(container)) pyramid.untiered = noteList(container);
  else if (isObj(container)) pyramid.untiered = noteList(first(container, ['all', 'general', 'untiered', 'other']));
  else pyramid.untiered = noteList(first(o, ['general_notes', 'generalNotes', 'all_notes', 'allNotes']));
  return pyramid;
}

function yearOf(v: unknown): number | undefined {
  const n = typeof v === 'number' ? v : typeof v === 'string' ? parseInt(v, 10) : NaN;
  return Number.isInteger(n) && n >= 1700 && n <= 2100 ? n : undefined;
}

function genderOf(v: unknown): ExtractedFragrance['gender'] {
  const s = str(v)?.toLowerCase();
  if (!s) return undefined;
  if (/unisex|shared|both/.test(s)) return 'unisex';
  if (/women|female|feminine|her\b/.test(s)) return 'feminine';
  if (/men|male|masculine|him\b/.test(s)) return 'masculine';
  return undefined;
}

/** Reads one fragrance from an object, or returns null when name or house is missing. */
export function extractFragrance(o: Obj): ExtractedFragrance | null {
  const name = str(first(o, ['name', 'perfume', 'title', 'fragrance']) as unknown);
  const house = nameOf(first(o, ['house', 'brand', 'maker', 'designer', 'house_name', 'brand_name']));
  if (!name || !house) return null;

  const accordsRaw = first(o, ['accords', 'main_accords', 'mainAccords']);
  const accords = Array.isArray(accordsRaw)
    ? accordsRaw
        .map((a): { name: string; strength?: number } | null => {
          const n = nameOf(a);
          if (!n) return null;
          const s = isObj(a) ? first(a, ['strength', 'weight', 'percentage', 'score']) : undefined;
          return typeof s === 'number' ? { name: n, strength: s } : { name: n };
        })
        .filter((a): a is { name: string; strength?: number } => !!a)
    : undefined;

  const perfumersRaw = first(o, ['perfumers', 'perfumer', 'noses', 'nose']);
  const perfumers = Array.isArray(perfumersRaw) ? noteList(perfumersRaw) : str(perfumersRaw) ? [str(perfumersRaw)!] : undefined;

  const result: ExtractedFragrance = { name, house, notes: pyramidOf(o) };
  const sourceId = str(first(o, ['slug', 'id', 'key']) as unknown) ?? (typeof o.id === 'number' ? String(o.id) : undefined);
  if (sourceId) result.sourceId = sourceId;
  const url = str(first(o, ['url', 'link', 'page', 'scento_url', 'href']) as unknown);
  if (url && /^https?:\/\//.test(url)) result.url = url;
  const year = yearOf(first(o, ['year', 'release_year', 'releaseYear', 'launched']));
  if (year) result.year = year;
  const conc = str(first(o, ['concentration', 'oil_type', 'oilType', 'type']) as unknown);
  if (conc && /parfum|toilette|cologne|extrait|edp|edt|perfume|oil/i.test(conc)) result.concentration = conc;
  const gender = genderOf(first(o, ['gender', 'audience', 'for']));
  if (gender) result.gender = gender;
  const family = nameOf(first(o, ['family', 'scent_family', 'scentFamily', 'olfactive_family']));
  if (family) result.family = family;
  if (perfumers?.length) result.perfumers = perfumers;
  if (accords?.length) result.accords = accords;
  const description = str(first(o, ['description', 'portrait', 'summary']) as unknown);
  if (description) result.description = description.slice(0, 2000);
  return result;
}

/** Walks any JSON value and returns every fragrance-looking object in it (depth-limited). */
export function extractAll(value: unknown, depth = 0): ExtractedFragrance[] {
  if (depth > 6) return [];
  if (Array.isArray(value)) return value.flatMap((v) => extractAll(v, depth + 1));
  if (!isObj(value)) return [];
  const self = extractFragrance(value);
  if (self) return [self];
  return Object.values(value).flatMap((v) => extractAll(v, depth + 1));
}
