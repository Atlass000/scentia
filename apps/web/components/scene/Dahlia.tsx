import { useId } from 'react';

// A drawn dahlia (our own artwork, no photograph): concentric rings of petals that slowly open and close.
// Decorative only: aria-hidden, no pointer events. Colours come from the scene class (see globals.css), motion from CSS classes
// (the CSP forbids inline style attributes). Deterministic: the same markup on server and client.
export type FlowerKind = 'dahlia' | 'layered' | 'five' | 'six' | 'spike' | 'daisy' | 'four';

type Ring = { n: number; r: number; w: number; round?: boolean };

// Our own simple drawings, one family per kind of flower note. Not botanical illustrations.
const kinds: Record<FlowerKind, Ring[]> = {
  dahlia: [
    { n: 28, r: 1.0, w: 0.5 },
    { n: 26, r: 0.9, w: 0.5 },
    { n: 24, r: 0.8, w: 0.52 },
    { n: 22, r: 0.7, w: 0.54 },
    { n: 20, r: 0.6, w: 0.56 },
    { n: 16, r: 0.5, w: 0.6 },
    { n: 14, r: 0.4, w: 0.66 },
    { n: 12, r: 0.3, w: 0.75 },
    { n: 9, r: 0.2, w: 0.9 },
  ],
  layered: [
    { n: 5, r: 1.0, w: 1.5, round: true },
    { n: 5, r: 0.88, w: 1.45, round: true },
    { n: 5, r: 0.74, w: 1.4, round: true },
    { n: 5, r: 0.6, w: 1.35, round: true },
    { n: 4, r: 0.46, w: 1.3, round: true },
    { n: 3, r: 0.32, w: 1.25, round: true },
    { n: 3, r: 0.2, w: 1.2, round: true },
  ],
  five: [
    { n: 5, r: 1.0, w: 1.7, round: true },
    { n: 5, r: 0.62, w: 1.4, round: true },
    { n: 5, r: 0.24, w: 1.1, round: true },
  ],
  six: [
    { n: 6, r: 1.0, w: 0.95 },
    { n: 6, r: 0.8, w: 0.85 },
    { n: 6, r: 0.4, w: 0.7 },
  ],
  daisy: [
    { n: 24, r: 1.0, w: 0.3 },
    { n: 24, r: 0.9, w: 0.3 },
    { n: 20, r: 0.78, w: 0.32 },
    { n: 16, r: 0.3, w: 0.5, round: true },
  ],
  four: [
    { n: 4, r: 1.0, w: 1.5, round: true },
    { n: 4, r: 0.7, w: 1.3, round: true },
    { n: 4, r: 0.4, w: 1.1, round: true },
  ],
  spike: [
    { n: 14, r: 1.0, w: 0.3 },
    { n: 14, r: 0.78, w: 0.34 },
    { n: 10, r: 0.5, w: 0.4 },
  ],
};

function petal(length: number, width: number, round: boolean): string {
  const w = width * length * (round ? 0.3 : 0.27);
  if (round) return `M0 0 C ${w} ${-length * 0.15} ${w * 1.1} ${-length * 0.95} 0 ${-length} C ${-w * 1.1} ${-length * 0.95} ${-w} ${-length * 0.15} 0 0 Z`;
  return `M0 0 C ${w} ${-length * 0.25} ${w} ${-length * 0.8} 0 ${-length} C ${-w} ${-length * 0.8} ${-w} ${-length * 0.25} 0 0 Z`;
}

export function Dahlia({ className = '', kind = 'dahlia' }: { className?: string; kind?: FlowerKind }) {
  const rings = kinds[kind];
  const id = useId().replace(/:/g, '');
  return (
    <svg viewBox="-500 -500 1000 1000" aria-hidden="true" focusable="false" className={`pointer-events-none ${className}`}>
      <defs>
        <radialGradient id={`${id}-g`} cx="0" cy="0" r="500" gradientUnits="userSpaceOnUse">
          <stop offset="0" className="flower-stop-core" />
          <stop offset="0.55" className="flower-stop-mid" />
          <stop offset="1" className="flower-stop-tip" />
        </radialGradient>
      </defs>
      {rings.map((ring, i) => (
        <g key={i} className={`flower-ring flower-ring-${i % 9}`}>
          {Array.from({ length: ring.n }, (_, k) => (
            <path
              key={k}
              d={petal(480 * ring.r, ring.w, ring.round === true)}
              transform={`rotate(${(360 / ring.n) * k + (i % 2 ? 180 / ring.n : 0)})`}
              fill={`url(#${id}-g)`}
              className="flower-petal"
              strokeWidth="1.5"
            />
          ))}
        </g>
      ))}
      <circle r="26" className="flower-heart" />
    </svg>
  );
}
