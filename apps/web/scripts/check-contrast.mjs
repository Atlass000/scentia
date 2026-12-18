// WCAG 2.2 AA contrast check for the colour tokens in app/globals.css.
import { readFileSync } from 'node:fs';

const css = readFileSync(new URL('../app/globals.css', import.meta.url), 'utf8');
const colour = {};
for (const m of css.matchAll(/--color-([\w-]+):\s*(#[0-9a-fA-F]{6})/g)) colour[m[1]] = m[2];

const channel = (v) => {
  const s = v / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
};
const luminance = (hex) => {
  const n = Number.parseInt(hex.slice(1), 16);
  return 0.2126 * channel((n >> 16) & 255) + 0.7152 * channel((n >> 8) & 255) + 0.0722 * channel(n & 255);
};
const ratio = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

// [foreground, background, minimum ratio]: 4.5 for text, 3 for borders, focus rings and other UI parts.
const pairs = [
  ['ink', 'surface', 4.5],
  ['ink', 'surface-raised', 4.5],
  ['accent', 'surface', 4.5],
  ['accent', 'surface-raised', 4.5],
  ['muted', 'surface', 4.5],
  ['muted', 'surface-raised', 4.5],
  ['brand-fg', 'brand', 4.5],
  ['danger', 'danger-bg', 4.5],
  ['success', 'success-bg', 4.5],
  ['line-strong', 'surface-raised', 3],
  ['focus', 'surface', 3],
  ['focus', 'surface-raised', 3],
];

let failed = 0;
for (const [fg, bg, min] of pairs) {
  if (!colour[fg] || !colour[bg]) {
    console.error(`token missing: ${fg} or ${bg}`);
    failed++;
    continue;
  }
  const r = ratio(colour[fg], colour[bg]);
  const ok = r >= min;
  if (!ok) failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${fg} on ${bg}: ${r.toFixed(2)} (min ${min})`);
}
if (failed > 0) process.exit(1);
