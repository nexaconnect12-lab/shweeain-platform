import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { POSTAL_DISTANCES } from '@/lib/config';
import * as P from '@/lib/search-params';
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
      area: ['7', '3', 'x'],
      maxDeposit: '900',
      bathroom: ['attached', 'unknown'],
      furnishing: ['partial', 'full'],
      bed: 'queen',
      smoking: 'not_allowed',
      visitors: 'allowed',
      pets: ['restricted', 'allowed'],
      advertiser: 'owner',
      people: '2',
      sharing: '3',
      ownerStaying: 'no',
      forGender: 'female',
      verified: '1',
      couples: '1',
      photos: '1',
      amenity: ['6', '1', '6', 'x', '0'],
      noAgentFee: '1',
      moveIn: '2027-02-01',
      sort: 'price_asc',
      cursor: 'abc_DEF-123',
    });
    expect(s).toEqual({
      stations: [3, 12],
      lines: ['EWL', 'NSL'],
      areas: [3, 7],
      keywords: null,
      distance: 800,
      postal: null,
      within: null,
      basis: 'per_room',
      min: 500,
      max: 1200,
      maxDeposit: 900,
      arrangements: ['whole_room'],
      propertyTypes: ['hdb'],
      roomTypes: ['common', 'master'],
      cooking: ['light'],
      bathrooms: ['attached'],
      furnishing: ['full', 'partial'],
      beds: ['queen'],
      smoking: ['not_allowed'],
      visitors: ['allowed'],
      pets: ['allowed', 'restricted'],
      advertiserTypes: ['owner'],
      people: 2,
      sharing: 3,
      ownerStaying: 'no',
      forGender: 'female',
      contactVerified: true,
      couplesWelcome: true,
      hasPhotos: true,
      amenities: [1, 6],
      noAgentFee: true,
      moveIn: '2027-02-01',
      sort: 'price_asc',
      cursor: 'abc_DEF-123',
    });
  });

  it('sends every filter by its API name and keeps them all in the URL', () => {
    const query =
      '?station=5&area=3&area=7&maxDeposit=900&room=master&cooking=light&bathroom=attached&furnishing=full&bed=queen&smoking=not_allowed' +
      '&visitors=allowed&pets=allowed&advertiser=owner&people=2&sharing=3&ownerStaying=no&forGender=male&verified=1&couples=1&photos=1';
    const params: Record<string, string[]> = {};
    new URLSearchParams(query).forEach((value, key) => (params[key] ??= []).push(value));
    const s = parseSearch(params);
    expect(toQuery(s)).toBe(query);
    expect(toFilter(s, 'SG')).toEqual({
      filterVersion: 1,
      country: 'SG',
      location: { stations: [5], maxDistanceM: 1000, areas: [3, 7] },
      maxDeposit: 900,
      roomTypes: ['master'],
      cooking: ['light'],
      bathroomTypes: ['attached'],
      furnishing: ['full'],
      bedTypes: ['queen'],
      smoking: ['not_allowed'],
      visitors: ['allowed'],
      pets: ['allowed'],
      advertiserTypes: ['owner'],
      groupSize: 2,
      maxSharing: 3,
      ownerStaying: 'no',
      forGender: 'male',
      contactVerified: true,
      couplesWelcome: true,
      hasPhotos: true,
      sort: 'best_match',
    });
  });

  it('search words are cleaned, sent and kept in the URL', () => {
    const s = parseSearch({ q: '  condo\u0000 ကလီမန်တီ ' });
    expect(s.keywords).toBe('condo  ကလီမန်တီ');
    expect(toFilter(s, 'SG')).toEqual({ filterVersion: 1, country: 'SG', keywords: 'condo  ကလီမန်တီ', sort: 'best_match' });
    expect(new URLSearchParams(toQuery(s)).get('q')).toBe('condo  ကလီမန်တီ');
    expect(parseSearch({ q: ' \n ' }).keywords).toBeNull();
    expect(parseSearch({ q: 'a'.repeat(500) }).keywords).toHaveLength(P.MAX_KEYWORD_LENGTH);
  });

  it('an area alone is a location without a distance or a nearest-station order', () => {
    const s = parseSearch({ area: '4', distance: '800', sort: 'nearest_mrt' });
    expect(toFilter(s, 'SG')).toEqual({ filterVersion: 1, country: 'SG', location: { areas: [4] }, sort: 'best_match' });
  });

  it('a postal code is searched near its point, the nearest rooms first unless another order is chosen', () => {
    const point = { postalCode: '560123', latitude: 1.301, longitude: 103.812 };
    const s = parseSearch({ postal: '560 123', within: '3000', sort: '' });
    expect(toQuery(s)).toBe('?postal=560123&within=3000');
    expect(toFilter(s, 'SG', point)).toEqual({
      filterVersion: 1,
      country: 'SG',
      location: { point: { lat: 1.301, lng: 103.812, radiusM: 3000, postalCode: '560123' } },
      sort: 'nearest_point',
    });
    const plain = parseSearch({ postal: '560123', within: '777', sort: 'best_match' });
    expect(plain.within).toBeNull();
    expect(toQuery(plain)).toBe('?postal=560123&sort=best_match');
    expect(toFilter(plain, 'SG', point)).toMatchObject({ location: { point: { radiusM: P.DEFAULT_POSTAL_DISTANCE } }, sort: 'best_match' });
    // Not a postal code: no distance and no order that needs one.
    expect(parseSearch({ postal: '5601', within: '3000', sort: 'nearest_point' })).toMatchObject({ postal: null, within: null, sort: 'best_match' });
  });

  it('postal distances stay within what the API accepts (contract)', () => {
    const settings = JSON.parse(
      readFileSync(fileURLToPath(new URL('../../../../src/Services/Search/ShweEain.Search.Api/appsettings.json', import.meta.url)), 'utf8'),
    ) as { Search: { Location: { MaxPointRadiusMeters: number } } };
    expect(Math.max(...POSTAL_DISTANCES)).toBeLessThanOrEqual(settings.Search.Location.MaxPointRadiusMeters);
    expect(POSTAL_DISTANCES).toContain(P.DEFAULT_POSTAL_DISTANCE);
  });

  it('drops people, rules and switches the API would refuse or that were not chosen', () => {
    const s = parseSearch({ people: '9', sharing: '0', ownerStaying: 'maybe', forGender: 'both', verified: 'yes', photos: '', maxDeposit: '-1', pets: 'unknown', area: '' });
    expect(toFilter(s, 'SG')).toEqual({ filterVersion: 1, country: 'SG', sort: 'best_match' });
  });

  it('offers exactly the values the API accepts (contract)', () => {
    const file = (name: string) =>
      readFileSync(fileURLToPath(new URL(`../../../../src/Services/Search/ShweEain.Search.Application/${name}`, import.meta.url)), 'utf8');
    const values = file('SearchValues.cs');
    const server = (name: string) => [...new RegExp(`${name} = Set\\(([^)]*)\\)`).exec(values)![1]!.matchAll(/"([a-z_]+)"/g)].map((m) => m[1]).sort();
    const pairs: [readonly string[], string][] = [
      [P.PRICE_BASES, 'PriceBases'],
      [P.ARRANGEMENTS, 'Arrangements'],
      [P.PROPERTY_TYPES, 'PropertyTypes'],
      [P.ROOM_TYPES, 'RoomTypes'],
      [P.COOKING, 'CookingPolicies'],
      [P.BATHROOMS, 'BathroomTypes'],
      [P.FURNISHING, 'Furnishings'],
      [P.BEDS, 'BedTypes'],
      [P.HOUSE_RULES, 'HouseRulePolicies'],
      [P.YES_NO, 'YesNo'],
      [P.GENDERS, 'SearcherGenders'],
      [P.ADVERTISER_TYPES, 'AdvertiserTypes'],
    ];
    for (const [mine, name] of pairs) expect([...mine].sort(), name).toEqual(server(name));
    expect(file('SearchFilterValidator.cs')).toContain(`Range(filter.GroupSize, 1, ${P.MAX_PEOPLE}, "groupSize")`);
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
