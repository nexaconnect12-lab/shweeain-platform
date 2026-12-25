import { DISTANCES } from './config';

// The website's search URL (`/my/search?station=12&distance=800&basis=per_room&max=1200`) and the SearchFilter v1 body
// it becomes (SEARCH_FILTER_SPECIFICATION §2). Values the API would refuse are dropped here, never guessed; an
// unspecified filter is left out, never sent as "none". Limits mirror Search.Api's settings, like the app (K-65).

export const PRICE_BASES = ['per_person', 'per_bed', 'per_room', 'per_property'] as const;
export const ARRANGEMENTS = ['whole_room', 'shared_room', 'bed_space', 'entire_property'] as const;
export const PROPERTY_TYPES = ['hdb', 'condo', 'apartment', 'landed', 'shophouse', 'other'] as const;
export const ROOM_TYPES = ['master', 'common', 'junior', 'study', 'studio', 'utility', 'other'] as const;
export const COOKING = ['full', 'light', 'none'] as const;
export const SORTS = ['best_match', 'price_asc', 'price_desc', 'lowest_move_in', 'nearest_mrt', 'latest'] as const;
export const DEFAULT_DISTANCE = 1000;
const MAX_STATIONS = 30;
const MAX_LINES = 10;
export const MAX_AMENITIES = 20;
const MAX_PRICE = 100_000;

export interface WebSearch {
  stations: number[];
  lines: string[];
  distance: number | null;
  basis: (typeof PRICE_BASES)[number] | null;
  min: number | null;
  max: number | null;
  arrangements: string[];
  propertyTypes: string[];
  roomTypes: string[];
  cooking: string[];
  /** A room must state all of them. */
  amenities: number[];
  noAgentFee: boolean;
  moveIn: string | null;
  sort: (typeof SORTS)[number];
  cursor: string | null;
}

export type RawParams = Record<string, string | string[] | undefined>;

function all(params: RawParams, key: string): string[] {
  const value = params[key];
  return value === undefined ? [] : (Array.isArray(value) ? value : [value]).slice(0, 50);
}

function first(params: RawParams, key: string): string | undefined {
  return all(params, key)[0];
}

function oneOf<T extends string>(values: readonly T[], value: string | undefined): T | null {
  return value !== undefined && (values as readonly string[]).includes(value) ? (value as T) : null;
}

function choices(values: readonly string[], params: RawParams, key: string): string[] {
  return [...new Set(all(params, key).filter((v) => values.includes(v)))].sort();
}

function amount(value: string | undefined): number | null {
  if (value === undefined || !/^\d{1,6}$/.test(value)) {
    return null;
  }

  const n = Number(value);
  return n <= MAX_PRICE ? n : null;
}

function date(value: string | undefined): string | null {
  if (value === undefined || !/^\d{4}-\d{2}-\d{2}$/.test(value)) {
    return null;
  }

  const d = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(d.getTime()) && d.toISOString().startsWith(value) ? value : null;
}

function ids(params: RawParams, key: string, max: number): number[] {
  return [...new Set(all(params, key).filter((s) => /^\d{1,9}$/.test(s)).map(Number))]
    .filter((s) => s > 0)
    .sort((a, b) => a - b)
    .slice(0, max);
}

export function parseSearch(params: RawParams): WebSearch {
  const stations = ids(params, 'station', MAX_STATIONS);
  const lines = [...new Set(all(params, 'line').filter((l) => /^[A-Z]{2,4}$/.test(l)))].sort().slice(0, MAX_LINES);
  const hasLocation = stations.length > 0 || lines.length > 0;
  const distanceRaw = Number(first(params, 'distance'));
  const distance = hasLocation && (DISTANCES as readonly number[]).includes(distanceRaw) ? distanceRaw : null;
  const basis = oneOf(PRICE_BASES, first(params, 'basis'));
  let min = basis ? amount(first(params, 'min')) : null;
  let max = basis ? amount(first(params, 'max')) : null;
  if (min !== null && max !== null && min > max) {
    min = null;
    max = null;
  }

  const sortRaw = oneOf(SORTS, first(params, 'sort')) ?? 'best_match';
  const sort =
    (sortRaw === 'nearest_mrt' && !hasLocation) || ((sortRaw === 'price_asc' || sortRaw === 'price_desc') && !basis)
      ? 'best_match'
      : sortRaw;
  const cursorRaw = first(params, 'cursor');
  return {
    stations,
    lines,
    distance,
    basis,
    min,
    max,
    arrangements: choices(ARRANGEMENTS, params, 'arrangement'),
    propertyTypes: choices(PROPERTY_TYPES, params, 'type'),
    roomTypes: choices(ROOM_TYPES, params, 'room'),
    cooking: choices(COOKING, params, 'cooking'),
    amenities: ids(params, 'amenity', MAX_AMENITIES),
    noAgentFee: first(params, 'noAgentFee') === '1',
    moveIn: date(first(params, 'moveIn')),
    sort,
    cursor: cursorRaw !== undefined && /^[A-Za-z0-9_\-.~=+/]{1,1024}$/.test(cursorRaw) ? cursorRaw : null,
  };
}

/** The SearchFilter v1 body for this search. */
export function toFilter(search: WebSearch, country: string): Record<string, unknown> {
  const hasLocation = search.stations.length > 0 || search.lines.length > 0;
  return {
    filterVersion: 1,
    country,
    ...(hasLocation && {
      location: {
        ...(search.stations.length > 0 && { stations: search.stations }),
        ...(search.lines.length > 0 && { lines: search.lines }),
        maxDistanceM: search.distance ?? DEFAULT_DISTANCE,
      },
    }),
    ...(search.basis && {
      price: { basis: search.basis, ...(search.min !== null && { min: search.min }), ...(search.max !== null && { max: search.max }) },
    }),
    ...(search.noAgentFee && { noAgentFee: true }),
    ...(search.roomTypes.length > 0 && { roomTypes: search.roomTypes }),
    ...(search.arrangements.length > 0 && { arrangements: search.arrangements }),
    ...(search.propertyTypes.length > 0 && { propertyTypes: search.propertyTypes }),
    ...(search.cooking.length > 0 && { cooking: search.cooking }),
    ...(search.amenities.length > 0 && { requiredAmenities: search.amenities }),
    ...(search.moveIn && { availability: { moveIn: search.moveIn } }),
    sort: search.sort,
  };
}

/** The canonical query string (stable order, defaults left out), with an optional cursor. */
export function toQuery(search: WebSearch, cursor: string | null = null): string {
  const q = new URLSearchParams();
  search.stations.forEach((s) => q.append('station', String(s)));
  search.lines.forEach((l) => q.append('line', l));
  if (search.distance !== null) q.set('distance', String(search.distance));
  if (search.basis) q.set('basis', search.basis);
  if (search.min !== null) q.set('min', String(search.min));
  if (search.max !== null) q.set('max', String(search.max));
  search.arrangements.forEach((v) => q.append('arrangement', v));
  search.propertyTypes.forEach((v) => q.append('type', v));
  search.roomTypes.forEach((v) => q.append('room', v));
  search.cooking.forEach((v) => q.append('cooking', v));
  search.amenities.forEach((v) => q.append('amenity', String(v)));
  if (search.noAgentFee) q.set('noAgentFee', '1');
  if (search.moveIn) q.set('moveIn', search.moveIn);
  if (search.sort !== 'best_match') q.set('sort', search.sort);
  if (cursor) q.set('cursor', cursor);
  const text = q.toString();
  return text === '' ? '' : `?${text}`;
}
