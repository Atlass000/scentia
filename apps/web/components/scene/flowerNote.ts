import type { PyramidDto } from '@/client/catalog';
import type { FlowerKind } from './Dahlia';

// Which drawing a flower note gets. Matches English and Turkish note names; anything else is not a flower we can draw.
const rules: { kind: FlowerKind; pattern: RegExp }[] = [
  { kind: 'layered', pattern: /\b(rose|peony|gardenia)\b|g[üu]l\b|şakayık|sakayik|gardenya/i },
  { kind: 'five', pattern: /jasmine|orange blossom|neroli|violet|geranium|ylang|yasemin|menekşe|menekse|portakal çiçeği|sardunya/i },
  { kind: 'six', pattern: /lily|tuberose|iris|orchid|lotus|magnolia|zambak|tüberoz|tuberoz|süsen|susen|orkide|nilüfer|nilufer|manolya/i },
  { kind: 'daisy', pattern: /daisy|chamomile|papatya|ba[sş]ak/i },
  { kind: 'four', pattern: /lilac|syringa|lila\b|leylak/i },
  { kind: 'spike', pattern: /lavender|lavanta/i },
];

export function flowerKindOf(name: string): FlowerKind | null {
  return rules.find((r) => r.pattern.test(name))?.kind ?? null;
}

// The dominant flower note of a fragrance: highest weight among its flower notes (top 1, heart 2, base 3), ties by name.
export function dominantFlower(notes: PyramidDto): { name: string; kind: FlowerKind } | null {
  const weights = new Map<string, { w: number; kind: FlowerKind }>();
  const add = (list: PyramidDto['top'], w: number) => {
    for (const n of list) {
      const kind = flowerKindOf(n.name);
      if (kind) weights.set(n.name, { kind, w: (weights.get(n.name)?.w ?? 0) + w });
    }
  };
  add(notes.top, 1);
  add(notes.heart, 2);
  add(notes.base, 3);
  add(notes.other, 1);
  const best = [...weights.entries()].sort((a, b) => b[1].w - a[1].w || a[0].localeCompare(b[0]))[0];
  return best ? { name: best[0], kind: best[1].kind } : null;
}
