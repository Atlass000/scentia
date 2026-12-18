// Four pictures of one flower, bud to full bloom. CSS cross-fades them: bud, opening, open, then closing again
// (see .bloom-frame in globals.css). Plain <img> on purpose: next/image adds an inline style, which the CSP forbids.
// Decorative: the flower note is also written as text. Reduced motion shows the open flower.
export function FlowerPhoto({ slug, className = '' }: { slug: string; className?: string }) {
  return (
    <div aria-hidden="true" className={`pointer-events-none ${className}`}>
      {[1, 2, 3, 4].map((n) => (
        // eslint-disable-next-line @next/next/no-img-element
        <img
          key={n}
          src={`/flowers/${slug}-${n}.jpg`}
          alt=""
          width={800}
          height={800}
          loading="lazy"
          decoding="async"
          fetchPriority="low"
          className={`bloom-frame bloom-frame-${n} absolute inset-0 h-full w-full object-contain mix-blend-screen`}
        />
      ))}
    </div>
  );
}
