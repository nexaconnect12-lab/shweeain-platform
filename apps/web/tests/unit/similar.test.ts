import { describe, expect, it } from 'vitest';
import { parseSearch, toQuery } from '@/lib/search-params';
import { mapOf, similarTo } from '@/lib/similar';
import type { Listing } from '@/lib/types';

const listing = (amount: number, forGender?: string, basis = 'per_room') => ({ price: { amount, basis, currency: 'SGD', period: 'monthly' }, houseRules: { forGender } }) as unknown as Listing;

describe('rooms like this one', () => {
  it('are near the same station for about the same price, and the address leads to the same search', () => {
    const search = similarTo(listing(850), 101);
    expect(search).toMatchObject({ stations: [101], basis: 'per_room', min: 637, max: 1063, forGender: null });
    expect(parseSearch(Object.fromEntries(new URLSearchParams(toQuery(search))))).toEqual(search);
  });

  it('are for women or men only when the ad is', () => {
    expect(similarTo(listing(850, 'female'), 1).forGender).toBe('female');
    for (const other of ['both', 'unknown', undefined]) {
      expect(similarTo(listing(850, other), 1).forGender).toBeNull();
    }
  });

  it('never ask for more than the search accepts', () => expect(similarTo(listing(95_000), 1).max).toBe(100_000));
});

it('the map link names the station with its codes', () => {
  const station = { stationId: 1, name: { en: "Queen's Road", my: null }, codes: ['NS1', 'EW2'], lineColours: [], distanceM: 1, straightLine: true };
  expect(new URL(mapOf(station)).searchParams.get('query')).toBe("Queen's Road MRT Station (NS1/EW2) Singapore");
});
