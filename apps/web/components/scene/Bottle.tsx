// A generic bottle silhouette with a light label that carries the real house and name. It is not a photograph of the product:
// we hold no packshots (docs/INTEGRATIONS.md). Transparent glass, so the flower behind shows through.
function lines(name: string): string[] {
  const words = name.split(/\s+/).filter(Boolean);
  if (words.join(' ').length <= 12) return [words.join(' ')];
  const out: string[] = [''];
  for (const w of words) {
    const last = out.length - 1;
    if (`${out[last]} ${w}`.trim().length <= 12 || out.length === 2) out[last] = `${out[last]} ${w}`.trim();
    else out.push(w);
  }
  return out.slice(0, 2);
}

export function Bottle({ house, name, concentration, className = '' }: { house: string; name: string; concentration?: string | null; className?: string }) {
  const nameLines = lines(name.toUpperCase());
  const longest = Math.max(...nameLines.map((l) => l.length), 1);
  const size = Math.max(7, Math.min(13, 118 / longest / 0.68));
  return (
    <svg viewBox="0 0 200 320" role="img" aria-label={`${house} ${name}`} className={className}>
      <rect x="78" y="6" width="44" height="46" rx="6" className="bottle-cap" />
      <rect x="88" y="52" width="24" height="16" className="bottle-neck" />
      <rect x="18" y="68" width="164" height="244" rx="10" className="bottle-glass" />
      <rect x="34" y="112" width="132" height="150" className="bottle-label" />
      <text x="100" y="140" textAnchor="middle" className="bottle-house">{house.toUpperCase().slice(0, 22)}</text>
      {nameLines.map((l, i) => (
        <text key={l} x="100" y={188 + i * (size + 6)} textAnchor="middle" fontSize={size} className="bottle-name">{l}</text>
      ))}
      {concentration && <text x="100" y="246" textAnchor="middle" className="bottle-sub">{concentration.toUpperCase().slice(0, 24)}</text>}
    </svg>
  );
}
