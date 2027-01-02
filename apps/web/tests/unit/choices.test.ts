import { describe, expect, it } from 'vitest';
import { dictionary } from '@/i18n/dictionary';
import { placeOptions, stationLabel } from '@/lib/choices';
import { chosenPlaces, resolvePlace, withPlace } from '@/lib/place';
import { filtersUsed, parseSearch, placesOnly, toQuery } from '@/lib/search-params';
import type { Area, Station } from '@/lib/types';

const both = { en: dictionary('en'), my: dictionary('my') };
const station = (stationId: number, en: string, code?: string, my: string | null = null) =>
  ({ stationId, name: { en, my }, lines: code ? [{ stationCode: code }] : [] }) as unknown as Station;
const area = (areaId: number, en: string, parentId: number | null, my: string | null = null) => ({ areaId, name: { en, my }, parentId }) as unknown as Area;

const stations = [station(2, 'Synthetic Park', 'S2'), station(12, 'Synthetic Hill', 'S1', 'တောင်ကုန်း')];
const areas = [area(3, 'Synthetic Hill', 1), area(1, 'Region', null)];
const resolve = (text: string) => resolvePlace(text, stations, areas, both);

describe('suggestions of the search bar', () => {
  it('lists stations with their codes, then areas, each by name', () => {
    expect(placeOptions(stations, areas, 'en', both.en)).toBe(
      ['Synthetic Hill (S1)', 'Synthetic Park (S2)', 'All of Region', 'Synthetic Hill (area)'].map((v) => `<option value="${v}"></option>`).join(''),
    );
  });

  it('never lets a name become markup', () => {
    expect(placeOptions([station(1, '</option><script>"&\'')], [], 'en', both.en)).toBe('<option value="&#60;/option&#62;&#60;script&#62;&#34;&#38;&#39;"></option>');
  });
});

describe('what was typed into the search bar', () => {
  it.each([
    ['Synthetic Hill (S1)', { station: ['12'], area: [] }],
    ['  synthetic   hill (area) ', { station: [], area: ['3'] }],
    ['All of Region', { station: [], area: ['1'] }],
    ['s2', { station: ['2'], area: [] }],
    ['တောင်ကုန်း', { station: ['12'], area: [] }],
    ['Synthetic Hill', { station: ['12'], area: ['3'] }],
    ['Synthetic Hill MRT station', { station: ['12'], area: [] }],
    ['560 123', { station: [], area: [], postal: '560123' }],
    ['condo with pool', { station: [], area: [], q: 'condo with pool' }],
    ['   ', { station: [], area: [] }],
  ])('%s', (text, place) => expect(resolve(text)).toEqual(place));

  it('finds every suggestion again, in both languages', () => {
    for (const lang of ['en', 'my'] as const) {
      for (const s of stations) expect(resolve(stationLabel(s, lang)).station).toEqual([String(s.stationId)]);
    }
  });

  it('keeps the filters and adds to several chosen places', () => {
    const query = (raw: Record<string, string | string[]>, text: string) => toQuery(parseSearch(withPlace({ ...raw, place: text }, resolve(text))));
    expect(query({ distance: '800', cooking: 'light', cursor: 'c2' }, 's2')).toBe('?station=2&distance=800&cooking=light');
    expect(query({ station: '12', area: '1' }, 's2')).toBe('?station=2&station=12&area=1');
    expect(query({ postal: '111111' }, '560123')).toBe('?postal=560123');
    expect(query({ q: 'pool' }, '')).toBe('?q=pool');
  });
});

describe('the chosen places', () => {
  const show = (raw: Record<string, string | string[]>) =>
    chosenPlaces(parseSearch(raw), stations, areas, 'en', both.en).map((p) => [p.label, toQuery(p.without)]);

  it('are named, each with the search without it', () => {
    expect(show({})).toEqual([]);
    expect(show({ station: '2' })).toEqual([['Synthetic Park (S2)', '']]);
    expect(show({ area: '1' })).toEqual([['All of Region', '']]);
    expect(show({ station: '2', postal: '560123' })).toEqual([['Synthetic Park (S2)', '?postal=560123'], ['560123', '?station=2']]);
    expect(show({ line: 'NEL' })).toEqual([['NEL', '']]);
    expect(show({ station: '99' })).toEqual([['#99', '']]);
  });
});

describe('the filter button', () => {
  it('counts filters, not places, distance or order; prices are one filter', () => {
    expect(filtersUsed(parseSearch({ station: '2', distance: '800', sort: 'latest' }))).toBe(0);
    expect(filtersUsed(parseSearch({ basis: 'per_room', min: '1', max: '900', cooking: ['light', 'full'], photos: '1', q: 'pool' }))).toBe(4);
  });

  it('clears the filters and keeps the places', () => {
    expect(toQuery(placesOnly(parseSearch({ station: '2', distance: '800', basis: 'per_room', sort: 'price_asc', photos: '1' })))).toBe('?station=2&distance=800');
  });
});
