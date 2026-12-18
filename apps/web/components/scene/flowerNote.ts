import type { PyramidDto } from '@/client/catalog';
import type { FlowerKind } from './Dahlia';

// Photo set per flower: public/flowers/<slug>-1..4.jpg, from bud (1) to full bloom (4). Matches English and Turkish note names.
const photos: { slug: string; pattern: RegExp }[] = [
  { slug: 'gul', pattern: /\b(rose|roses)\b|g[üu]l\b/i },
  { slug: 'yasemin', pattern: /jasmine|jasmin|yasemin/i },
  { slug: 'sakayik', pattern: /peony|şakayık|sakayik/i },
  { slug: 'susen', pattern: /\biris\b|süsen|susen/i },
  { slug: 'menekse', pattern: /violet|menekşe|menekse/i },
  { slug: 'lavanta', pattern: /lavender|lavanta/i },
  { slug: 'zambak', pattern: /\blily\b|\blilies\b|zambak(?! vadisi)/i },
  { slug: 'inci-cicegi', pattern: /lily of the valley|muguet|inci çiçeği|vadi zambağı/i },
  { slug: 'portakal-cicegi', pattern: /orange blossom|neroli|portakal çiçeği/i },
  { slug: 'gardenya', pattern: /gardenia|gardenya/i },
  { slug: 'orkide', pattern: /orchid|orkide/i },
  { slug: 'nilufer', pattern: /water lily|nilüfer|nilufer/i },
  { slug: 'lotus', pattern: /lotus/i },
  { slug: 'manolya', pattern: /magnolia|manolya/i },
  { slug: 'papatya', pattern: /daisy|chamomile|papatya/i },
  { slug: 'leylak', pattern: /lilac|syringa|\blila\b|leylak/i },
  { slug: 'lale', pattern: /tulip|lale/i },
  { slug: 'nergis', pattern: /narcissus|daffodil|nergis/i },
  { slug: 'mimoza', pattern: /mimosa|mimoza/i },
  { slug: 'gelincik', pattern: /poppy|gelincik/i },
  { slug: 'hibiskus', pattern: /hibiscus|hibiskus/i },
  { slug: 'kamelya', pattern: /camellia|kamelya/i },
  { slug: 'kiraz-cicegi', pattern: /cherry blossom|sakura|kiraz çiçeği/i },
  { slug: 'frangipani', pattern: /frangipani|plumeria|tiare/i },
];

// Drawings for flower notes that have no photo set yet.
const drawings: { kind: FlowerKind; pattern: RegExp }[] = [
  { kind: 'five', pattern: /geranium|ylang|sardunya/i },
  { kind: 'six', pattern: /tuberose|tüberoz|tuberoz/i },
];

export type DominantFlower = { name: string; photo: string | null; kind: FlowerKind };

function lookup(name: string): { photo: string | null; kind: FlowerKind } | null {
  const photo = photos.find((p) => p.pattern.test(name));
  if (photo) return { photo: photo.slug, kind: 'dahlia' };
  const drawing = drawings.find((d) => d.pattern.test(name));
  return drawing ? { photo: null, kind: drawing.kind } : null;
}

// The dominant flower note of a fragrance: highest weight among its flower notes (top 1, heart 2, base 3), ties by name.
export function dominantFlower(notes: PyramidDto): DominantFlower | null {
  const weights = new Map<string, { w: number; photo: string | null; kind: FlowerKind }>();
  const add = (list: PyramidDto['top'], w: number) => {
    for (const n of list) {
      const hit = lookup(n.name);
      if (hit) weights.set(n.name, { ...hit, w: (weights.get(n.name)?.w ?? 0) + w });
    }
  };
  add(notes.top, 1);
  add(notes.heart, 2);
  add(notes.base, 3);
  add(notes.other, 1);
  const best = [...weights.entries()].sort((a, b) => b[1].w - a[1].w || a[0].localeCompare(b[0]))[0];
  return best ? { name: best[0], photo: best[1].photo, kind: best[1].kind } : null;
}
