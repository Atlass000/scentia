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
if (problems > 0) process.exit(1);
console.log(`i18n ok: ${files.length} languages, ${Object.keys(reference).length} keys each`);
