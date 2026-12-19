import { describe, expect, it } from 'vitest';
import { pickLanguage } from '@/lib/languages';

describe('pickLanguage', () => {
  it.each([
    [null, 'my'],
    ['', 'my'],
    ['fr-FR,fr;q=0.9', 'my'],
    ['en-GB,en;q=0.9', 'en'],
    ['my-MM,my;q=0.9,en;q=0.8', 'my'],
    ['en;q=0.5,my;q=0.8', 'my'],
    ['zh-CN,en;q=0.7,my;q=0.7', 'en'],
    ['en;q=0,my;q=0.1', 'my'],
    ['EN-us', 'en'],
    ['en;q=abc', 'en'],
  ])('%s → %s', (header, expected) => {
    expect(pickLanguage(header)).toBe(expected);
  });
});
