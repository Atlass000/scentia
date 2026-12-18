// For fragrances whose notes hold no flower we can draw: soft shapes that drift slowly. Decorative only.
const blobs = [
  { cx: -220, cy: -120, r: 260 },
  { cx: 240, cy: -160, r: 220 },
  { cx: 120, cy: 200, r: 280 },
  { cx: -260, cy: 190, r: 200 },
  { cx: 0, cy: 0, r: 180 },
];

export function Drift({ className = '' }: { className?: string }) {
  return (
    <svg viewBox="-500 -500 1000 1000" aria-hidden="true" focusable="false" className={`pointer-events-none ${className}`}>
      {blobs.map((b, i) => (
        <circle key={i} cx={b.cx} cy={b.cy} r={b.r} className={`drift-blob drift-blob-${i}`} />
      ))}
    </svg>
  );
}
