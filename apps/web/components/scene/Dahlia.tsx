import { useId } from 'react';

// A drawn dahlia (our own artwork, no photograph): concentric rings of petals that slowly open and close.
// Decorative only: aria-hidden, no pointer events. Colours come from the scene class (see globals.css), motion from CSS classes
// (the CSP forbids inline style attributes). Deterministic: the same markup on server and client.
const rings = [
  { n: 28, r: 1.0, w: 0.5 },
  { n: 26, r: 0.9, w: 0.5 },
  { n: 24, r: 0.8, w: 0.52 },
  { n: 22, r: 0.7, w: 0.54 },
  { n: 20, r: 0.6, w: 0.56 },
  { n: 16, r: 0.5, w: 0.6 },
  { n: 14, r: 0.4, w: 0.66 },
  { n: 12, r: 0.3, w: 0.75 },
  { n: 9, r: 0.2, w: 0.9 },
];

function petal(length: number, width: number): string {
  const w = width * length * 0.27;
  return `M0 0 C ${w} ${-length * 0.25} ${w} ${-length * 0.8} 0 ${-length} C ${-w} ${-length * 0.8} ${-w} ${-length * 0.25} 0 0 Z`;
}

export function Dahlia({ className = '' }: { className?: string }) {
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
        <g key={i} className={`flower-ring flower-ring-${i}`}>
          {Array.from({ length: ring.n }, (_, k) => (
            <path
              key={k}
              d={petal(480 * ring.r, ring.w)}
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
