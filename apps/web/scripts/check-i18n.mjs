// Fails when a language file misses a key, has an extra key, or changes the {placeholders} of a key.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const dir = new URL('../i18n/messages/', import.meta.url).pathname;
const files = readdirSync(dir).filter((f) => f.endsWith('.json'));
const load = (f) => JSON.parse(readFileSync(join(dir, f), 'utf8'));
const placeholders = (text) => [...text.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort().join(',');

const reference = load('en.json');
let problems = 0;
for (const file of files.filter((f) => f !== 'en.json')) {
  const messages = load(file);
  for (const key of Object.keys(reference)) {
    if (!(key in messages)) {
      console.error(`${file}: missing key "${key}"`);
      problems++;
    } else if (placeholders(messages[key]) !== placeholders(reference[key])) {
      console.error(`${file}: placeholders of "${key}" differ from en.json`);
      problems++;
    } else if (messages[key].trim() === '') {
      console.error(`${file}: empty text for "${key}"`);
      problems++;
    }
  }
  for (const key of Object.keys(messages)) {
    if (!(key in reference)) {
      console.error(`${file}: extra key "${key}" (not in en.json)`);
      problems++;
    }
  }
}
// Price history is "among prices we saw": no wording that promises a deal, a discount or an all-time low (F7 design).
const forbidden = {
  'en.json': /\b(discount|deal|bargain|sale|save|saving|savings|was|now)\b|lowest ever|all[- ]time|record low/i,
  'tr.json': /indirim|fırsat|kampanya|tasarruf|şimdi|eskiden|tüm zamanların|rekor/i,
};
for (const [file, pattern] of Object.entries(forbidden)) {
  if (!files.includes(file)) continue;
  for (const [key, text] of Object.entries(load(file))) {
    if (key.startsWith('offers.history.') && pattern.test(text)) {
      console.error(`${file}: "${key}" uses wording a price history must not use`);
      problems++;
    }
  }
}
if (problems > 0) process.exit(1);
console.log(`i18n ok: ${files.length} languages, ${Object.keys(reference).length} keys each`);
