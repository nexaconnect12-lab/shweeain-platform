import { describe, expect, it } from 'vitest';
import { parseSearch, toFilter, toQuery } from '@/lib/search-params';

describe('parseSearch', () => {
  it('keeps valid values in a canonical order and drops the rest', () => {
    const s = parseSearch({
      station: ['12', '3', '12', 'x', '-1', '0'],
      line: ['NSL', 'bad', 'EWL'],
      distance: '800',
      basis: 'per_room',
      min: '500',
      max: '1200',
      arrangement: ['whole_room', 'nope'],
      type: 'hdb',
      room: ['master', 'common'],
      cooking: 'light',
      amenity: ['6', '1', '6', 'x', '0'],
      noAgentFee: '1',
      moveIn: '2027-02-01',
      sort: 'price_asc',
      cursor: 'abc_DEF-123',
    });
    expect(s).toEqual({
      stations: [3, 12],
      lines: ['EWL', 'NSL'],
      distance: 800,
      basis: 'per_room',
      min: 500,
      max: 1200,
      arrangements: ['whole_room'],
      propertyTypes: ['hdb'],
      roomTypes: ['common', 'master'],
      cooking: ['light'],
      amenities: [1, 6],
      noAgentFee: true,
      moveIn: '2027-02-01',
      sort: 'price_asc',
      cursor: 'abc_DEF-123',
    });
  });

  it('sends the chosen amenities and keeps them in the URL', () => {
    const s = parseSearch({ amenity: ['6', '1'] });
    expect(toFilter(s, 'SG')).toEqual({ filterVersion: 1, country: 'SG', requiredAmenities: [1, 6], sort: 'best_match' });
    expect(toQuery(s)).toBe('?amenity=1&amenity=6');
    expect(parseSearch({ amenity: Array.from({ length: 40 }, (_, i) => String(i + 1)) }).amenities).toHaveLength(20);
  });

  it('never guesses: no basis means no price range, no location means no distance', () => {
    const s = parseSearch({ min: '500', max: '900', distance: '800' });
    expect(s.min).toBeNull();
    expect(s.max).toBeNull();
    expect(s.distance).toBeNull();
  });

  it('falls back to best match when the sort needs what is missing', () => {
    expect(parseSearch({ sort: 'nearest_mrt' }).sort).toBe('best_match');
    expect(parseSearch({ sort: 'price_desc' }).sort).toBe('best_match');
    expect(parseSearch({ sort: 'nearest_mrt', station: '1' }).sort).toBe('nearest_mrt');
    expect(parseSearch({ sort: 'evil' }).sort).toBe('best_match');
  });

  it('rejects impossible ranges, dates, distances and cursors', () => {
    const s = parseSearch({ station: '1', distance: '777', basis: 'per_bed', min: '900', max: '100', moveIn: '2027-02-30', cursor: '<script>' });
    expect(s.distance).toBeNull();
    expect(s.min).toBeNull();
    expect(s.max).toBeNull();
    expect(s.moveIn).toBeNull();
    expect(s.cursor).toBeNull();
    expect(parseSearch({ basis: 'per_bed', max: '9999999' }).max).toBeNull();
  });

  it('caps the number of stations at the API limit', () => {
    const many = Array.from({ length: 40 }, (_, i) => String(i + 1));
    expect(parseSearch({ station: many }).stations).toHaveLength(30);
  });
});

describe('toFilter', () => {
  it('builds SearchFilter v1 and leaves unspecified filters out', () => {
    expect(toFilter(parseSearch({}), 'SG')).toEqual({ filterVersion: 1, country: 'SG', sort: 'best_match' });
    expect(toFilter(parseSearch({ station: '5', basis: 'per_person', max: '700', noAgentFee: '1', moveIn: '2027-03-01' }), 'SG')).toEqual({
      filterVersion: 1,
      country: 'SG',
      location: { stations: [5], maxDistanceM: 1000 },
      price: { basis: 'per_person', max: 700 },
      noAgentFee: true,
      availability: { moveIn: '2027-03-01' },
      sort: 'best_match',
    });
  });
});

describe('toQuery', () => {
  it('round-trips and adds the cursor only when asked', () => {
    const s = parseSearch({ station: ['9', '2'], distance: '500', sort: 'latest' });
    expect(toQuery(s)).toBe('?station=2&station=9&distance=500&sort=latest');
    expect(toQuery(s, 'c2')).toBe('?station=2&station=9&distance=500&sort=latest&cursor=c2');
    expect(toQuery(parseSearch({}))).toBe('');
    expect(parseSearch(Object.fromEntries(new URLSearchParams(toQuery(s)).entries()))).toMatchObject({ distance: 500, sort: 'latest' });
  });
});
