import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { sharedEn, sharedMy } from '@/i18n/shared';

// The shared strings must say what the app says (apps/mobile/lib/l10n), so both products use the same words.
const arb = (lang: string) =>
  JSON.parse(readFileSync(fileURLToPath(new URL(`../../../mobile/lib/l10n/app_${lang}.arb`, import.meta.url)), 'utf8')) as Record<string, string>;
const plain = (s: string) => s.replace(/\{(\w+)(?:, ?(?:int|number))?\}/g, '{$1}');

describe('shared strings', () => {
  it.each([
    ['en', sharedEn],
    ['my', sharedMy],
  ] as const)('match the app (%s)', (lang, strings) => {
    const source = arb(lang);
    for (const [key, value] of Object.entries(strings)) {
      expect(source[key], key).toBeDefined();
      expect(value, key).toBe(plain(source[key]!));
    }
  });
});
