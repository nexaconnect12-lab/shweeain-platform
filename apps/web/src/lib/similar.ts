import { parseSearch, PRICE_BASES, type WebSearch } from './search-params';
import type { Listing, SearchItem } from './types';

/** The highest price the search accepts. */
const MAX_PRICE = 100_000;

/**
 * Rooms like this one, as in the app: near the same station, a quarter less to a quarter more in the same way of
 * paying, and for women or men only when this one is.
 */
export function similarTo(listing: Listing, stationId: number): WebSearch {
  const { amount, basis } = listing.price;
  const price = (n: number) => Math.min(MAX_PRICE, n);
  const gender = listing.houseRules.forGender;
  return {
    ...parseSearch({}),
    stations: [stationId],
    basis: PRICE_BASES.find((b) => b === basis) ?? null,
    min: price(Math.floor(amount * 0.75)),
    max: price(Math.ceil(amount * 1.25)),
    forGender: gender === 'male' || gender === 'female' ? gender : null,
  };
}

/** The station on a map, never the home: an ad does not say where that is. By name, because the search gives no position. */
export function mapOf(station: NonNullable<SearchItem['nearestStation']>): string {
  const codes = station.codes.length > 0 ? ` (${station.codes.join('/')})` : '';
  const query = new URLSearchParams({ api: '1', query: `${station.name.en ?? station.name.my ?? ''} MRT Station${codes} Singapore` });
  return `https://www.google.com/maps/search/?${query}`;
}
