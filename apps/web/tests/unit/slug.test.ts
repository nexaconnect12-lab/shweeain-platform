import { describe, expect, it } from 'vitest';
import { slugFor, slugify, stationSlugs } from '@/lib/slug';
import type { Station } from '@/lib/types';

const station = (stationId: number, en: string | null, code?: string): Station => ({
  stationId,
  name: { en, my: null },
  lines: code ? [{ lineCode: 'X', stationCode: code, colour: null }] : [],
  interchange: false,
});

describe('slugify', () => {
  it.each([
    ['Bishan', 'bishan'],
    ['Dhoby Ghaut', 'dhoby-ghaut'],
    ["Farrer Park ", 'farrer-park'],
    ['One-North', 'one-north'],
    ['Café & Bar', 'cafe-and-bar'],
    ['ဘီရှန်', ''],
  ])('%s → %s', (name, slug) => expect(slugify(name)).toBe(slug));
});

describe('stationSlugs', () => {
  it('makes shared names unique with the station code, whatever the input order', () => {
    const stations = [station(3, 'Garden', 'SE2'), station(1, 'Harbour', 'SN1'), station(2, 'Garden', 'SN2'), station(4, null)];
    const slugs = stationSlugs(stations);
    expect([...slugs.keys()].sort()).toEqual(['garden-se2', 'garden-sn2', 'harbour', 'station-4']);
    expect([...stationSlugs([...stations].reverse()).keys()].sort()).toEqual([...slugs.keys()].sort());
    expect(slugFor(slugs, 2)).toBe('garden-sn2');
  });

  it('falls back to the station ID when the code does not separate them', () => {
    const slugs = stationSlugs([station(1, 'Same', 'A1'), station(2, 'Same', 'A1')]);
    expect(slugs.size).toBe(2);
    expect([...slugs.keys()].sort()).toEqual(['same-2', 'same-a1']);
  });
});

describe('stationSlugs fallback', () => {
  it('never overwrites a station whose own slug equals a fallback', () => {
    const slugs = stationSlugs([station(2, 'Same', 'A1'), station(3, 'Same', 'A1'), station(9, 'Same 3')]);
    expect(slugs.size).toBe(3);
    expect(slugs.get('same-3')?.stationId).toBe(9);
  });
});
