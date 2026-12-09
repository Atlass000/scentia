import { CODE_ALPHABET, CODE_LENGTH, generateReferralCode } from './code';

describe('generateReferralCode', () => {
  test('has the fixed length and only readable characters', () => {
    for (let i = 0; i < 200; i++) {
      const code = generateReferralCode();
      expect(code).toHaveLength(CODE_LENGTH);
      for (const ch of code) expect(CODE_ALPHABET).toContain(ch);
    }
  });

  test('codes differ between calls', () => {
    const codes = new Set(Array.from({ length: 200 }, () => generateReferralCode()));
    expect(codes.size).toBe(200);
  });

  test('uses the injected random source', () => {
    expect(generateReferralCode(() => 0)).toBe(CODE_ALPHABET[0].repeat(CODE_LENGTH));
  });
});
