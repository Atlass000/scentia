// Thin blossoming branches on black (home page hero). Drawn by us, deterministic, decorative.
const stems = [
  { d: 'M-40 1000 C 40 700 120 520 330 380 S 640 160 800 40', blossoms: 22, seed: 3 },
  { d: 'M1060 960 C 960 760 820 640 640 600 S 380 520 260 420', blossoms: 18, seed: 7 },
  { d: 'M-40 420 C 160 400 300 330 420 200 S 560 60 620 -20', blossoms: 14, seed: 11 },
];

function point(d: string, t: number): [number, number] {
  // Cubic-ish interpolation along the stem's control polygon: good enough for scattered blossoms.
  const nums = d.match(/-?\d+(?:\.\d+)?/g)!.map(Number);
  const pts: [number, number][] = [];
  for (let i = 0; i < nums.length; i += 2) pts.push([nums[i]!, nums[i + 1]!]);
  const seg = Math.min(pts.length - 2, Math.floor(t * (pts.length - 1)));
  const local = t * (pts.length - 1) - seg;
  const a = pts[seg]!;
  const b = pts[seg + 1]!;
  return [a[0] + (b[0] - a[0]) * local, a[1] + (b[1] - a[1]) * local];
}

export function Branches({ className = '' }: { className?: string }) {
  return (
    <svg viewBox="0 0 1000 1000" preserveAspectRatio="xMidYMid slice" aria-hidden="true" focusable="false" className={`pointer-events-none ${className}`}>
      {stems.map((stem, s) => (
        <g key={s}>
          <path d={stem.d} className="branch-stem" fill="none" strokeWidth="3" strokeLinecap="round" />
          {Array.from({ length: stem.blossoms }, (_, k) => {
            const t = (k + 1) / (stem.blossoms + 1);
            const [x, y] = point(stem.d, t);
            const side = k % 2 ? 1 : -1;
            const off = 14 + ((k * stem.seed) % 5) * 7;
            const cx = x + side * off;
            const cy = y - off * 0.6;
            const size = 5 + ((k * 5 + stem.seed) % 4) * 1.6;
            return (
              <g key={k}>
                <path d={`M${x} ${y} Q${x + side * off * 0.3} ${y - off * 0.2} ${cx} ${cy}`} className="branch-stem" strokeWidth="1.2" />
                {[0, 1, 2, 3].map((j) => (
                  <circle
                    key={j}
                    cx={cx + Math.cos(j * 1.7 + k) * size * 0.9}
                    cy={cy + Math.sin(j * 1.7 + k) * size * 0.9}
                    r={size * (0.45 + (j % 2) * 0.15)}
                    className={(k + j) % 3 ? 'blossom' : 'blossom blossom-pale'}
                  />
                ))}
                {k % 4 === 0 && <ellipse cx={x - side * 12} cy={y + 12} rx="14" ry="5" transform={`rotate(${side * 35} ${x} ${y})`} className="leaf" />}
              </g>
            );
          })}
        </g>
      ))}
    </svg>
  );
}
