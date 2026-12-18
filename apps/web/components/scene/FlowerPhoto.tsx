import Image from 'next/image';

// Four photographs of one flower, bud to full bloom. CSS cross-fades them: bud, opening, open, then closing again
// (see .bloom-frame in globals.css). Decorative: the flower note is also written as text. Reduced motion shows the open flower.
export function FlowerPhoto({ slug, className = '' }: { slug: string; className?: string }) {
  return (
    <div aria-hidden="true" className={`pointer-events-none ${className}`}>
      {[1, 2, 3, 4].map((n) => (
        <Image
          key={n}
          src={`/flowers/${slug}-${n}.jpg`}
          alt=""
          width={312}
          height={312}
          unoptimized
          loading="lazy"
          fetchPriority="low"
          className={`bloom-frame bloom-frame-${n} absolute inset-0 h-full w-full object-contain mix-blend-screen`}
        />
      ))}
    </div>
  );
}
