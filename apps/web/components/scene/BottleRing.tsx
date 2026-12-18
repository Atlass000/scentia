import { useId } from 'react';

// Text set on a circle around the bottle. The text is decorative (the real heading is in the page), so the whole ring is aria-hidden.
// It turns slightly once on entry and then stays still (see .ring-turn in globals.css).
export function BottleRing({ text, className = '' }: { text: string; className?: string }) {
  const id = useId().replace(/:/g, '');
  const radius = 440;
  const circumference = 2 * Math.PI * radius;
  // Repeat short texts so letters never spread thin; keep the separator quiet.
  let line = text.trim();
  while (line.length < 84) line = `${line}  ·  ${text.trim()}`;
  return (
    <svg viewBox="-500 -500 1000 1000" aria-hidden="true" focusable="false" className={`pointer-events-none ${className}`}>
      <defs>
        <path id={`${id}-p`} d={`M 0 ${radius} A ${radius} ${radius} 0 1 1 0 ${-radius} A ${radius} ${radius} 0 1 1 0 ${radius}`} />
      </defs>
      <g className="ring-turn">
        <text className="ring-text" fill="currentColor">
          <textPath href={`#${id}-p`} textLength={circumference * 0.985} lengthAdjust="spacing">{line}</textPath>
        </text>
      </g>
    </svg>
  );
}
