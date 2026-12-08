import { readFileSync } from 'fs';
import { resolve } from 'path';
import {
  normalizeText,
  slugify,
  noteIdFor,
  noteIdsFor,
  canonicalHouse,
  cleanName,
  catalogIdFor,
  NOTE_VOCABULARY,
} from './normalize';

describe('normalizeText', () => {
  test('lowercases, strips accents and punctuation, collapses spaces', () => {
    expect(normalizeText('  Fougère   Royale!! ')).toBe('fougere royale');
    expect(normalizeText('Eau d’Hadrien')).toBe('eau d hadrien');
    expect(normalizeText('Rock & Roll')).toBe('rock and roll');
  });

  test('Turkish dotted/dotless i are folded', () => {
    expect(normalizeText('İRİS Işık')).toBe('iris isik');
  });
});

describe('slugify', () => {
  test('makes url-safe ids', () => {
    expect(slugify('Oud Wood')).toBe('oud-wood');
    expect(slugify("L'Homme Idéal")).toBe('l-homme-ideal');
    expect(slugify('No. 5')).toBe('no-5');
  });
});

describe('noteIdFor', () => {
  test('matches English names case-insensitively', () => {
    expect(noteIdFor('Rose')).toBe('rose');
    expect(noteIdFor('TONKA BEAN')).toBe('tonka-bean');
  });

  test('matches aliases', () => {
    expect(noteIdFor('Agarwood')).toBe('oud');
    expect(noteIdFor('Bulgarian Rose')).toBe('rose');
    expect(noteIdFor('orris root')).toBe('iris');
    expect(noteIdFor('Ylang Ylang')).toBe('ylang-ylang');
  });

  test('matches Turkish names', () => {
    expect(noteIdFor('Gül')).toBe('rose');
    expect(noteIdFor('Vanilya')).toBe('vanilla');
  });

  test('matches ids', () => {
    expect(noteIdFor('guaiac-wood')).toBe('guaiac-wood');
  });

  test('tolerates a trailing "notes"/"accord" and simple plurals', () => {
    expect(noteIdFor('Vanilla notes')).toBe('vanilla');
    expect(noteIdFor('Musks')).toBe('musk');
    expect(noteIdFor('Coffee accord')).toBe('coffee');
  });

  test('understands parenthetical forms used by sources ("Agarwood (Oud)")', () => {
    expect(noteIdFor('Agarwood (Oud)')).toBe('oud');
    expect(noteIdFor('Orris (Iris Root)')).toBe('iris');
    expect(noteIdFor('Tonka')).toBe('tonka-bean');
  });

  test('returns null for unknown notes instead of guessing', () => {
    expect(noteIdFor('Szechuan Pepper Flower Absolute X')).toBeNull();
    expect(noteIdFor('')).toBeNull();
  });
});

describe('noteIdsFor', () => {
  test('maps a list, de-duplicates and keeps unknown names aside', () => {
    expect(noteIdsFor(['Rose', 'Damask Rose', 'Oud', 'Mystery Note'])).toEqual({
      ids: ['rose', 'oud'],
      unknown: ['Mystery Note'],
    });
  });
});

describe('houses and names', () => {
  test('canonical house names', () => {
    expect(canonicalHouse('MFK')).toBe('Maison Francis Kurkdjian');
    expect(canonicalHouse('ysl')).toBe('Yves Saint Laurent');
    expect(canonicalHouse('  Tom Ford ')).toBe('Tom Ford');
  });

  test('cleanName removes a leading house name', () => {
    expect(cleanName('Tom Ford Oud Wood', 'Tom Ford')).toBe('Oud Wood');
    expect(cleanName('Oud Wood', 'Tom Ford')).toBe('Oud Wood');
    expect(cleanName('Dior Homme', 'Dior')).toBe('Dior Homme'); // the house is part of the real name
  });

  test('catalogIdFor is stable across spellings', () => {
    expect(catalogIdFor('Tom Ford', 'Oud Wood')).toBe('tom-ford--oud-wood');
    expect(catalogIdFor('tom ford', 'Tom Ford Oud Wood')).toBe('tom-ford--oud-wood');
    expect(catalogIdFor('MFK', 'Baccarat Rouge 540')).toBe('maison-francis-kurkdjian--baccarat-rouge-540');
  });
});

describe('vocabulary', () => {
  test('every note has a known family, unique id and TR/EN names', () => {
    const families = new Set(NOTE_VOCABULARY.families.map((f) => f.id));
    const ids = new Set<string>();
    for (const n of NOTE_VOCABULARY.notes) {
      expect(families.has(n.family)).toBe(true);
      expect(ids.has(n.id)).toBe(false);
      ids.add(n.id);
      expect(n.en.length).toBeGreaterThan(0);
      expect(n.tr.length).toBeGreaterThan(0);
    }
  });

  test('the app ships an identical copy of the vocabulary', () => {
    const server = readFileSync(resolve(__dirname, 'notes.json'), 'utf8');
    const app = readFileSync(resolve(__dirname, '../../../../app/src/constants/notes.json'), 'utf8');
    expect(app).toBe(server);
  });
});
