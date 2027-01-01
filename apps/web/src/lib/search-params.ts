import { DISTANCES, POSTAL_DISTANCES } from './config';
import type { SearchPoint } from './types';

// The website's search URL (`/my/search?station=12&distance=800&basis=per_room&max=1200`) and the SearchFilter v1 body
// it becomes (SEARCH_FILTER_SPECIFICATION §2). Values the API would refuse are dropped here, never guessed; an
// unspecified filter is left out, never sent as "none". Limits mirror Search.Api's settings, like the app (K-65).

export const PRICE_BASES = ['per_person', 'per_bed', 'per_room', 'per_property'] as const;
export const ARRANGEMENTS = ['whole_room', 'shared_room', 'bed_space', 'entire_property'] as const;
export const PROPERTY_TYPES = ['hdb', 'condo', 'apartment', 'landed', 'shophouse', 'other'] as const;
export const ROOM_TYPES = ['master', 'common', 'junior', 'study', 'studio', 'utility', 'other'] as const;
export const COOKING = ['full', 'light', 'none'] as const;
export const BATHROOMS = ['attached', 'shared'] as const;
export const FURNISHING = ['full', 'partial', 'none'] as const;
export const BEDS = ['single', 'super_single', 'queen', 'king', 'bunk', 'none'] as const;
export const HOUSE_RULES = ['allowed', 'restricted', 'not_allowed'] as const;
export const YES_NO = ['yes', 'no'] as const;
/** What a searcher picks; rooms for both fit either. */
export const GENDERS = ['male', 'female'] as const;
export const ADVERTISER_TYPES = ['owner', 'authorised_tenant', 'agent'] as const;
/** The largest group size and sharing the API accepts. */
export const MAX_PEOPLE = 8;
export const SORTS = ['best_match', 'price_asc', 'price_desc', 'lowest_move_in', 'nearest_mrt', 'nearest_point', 'latest'] as const;
export const DEFAULT_DISTANCE = 1000;
export const DEFAULT_POSTAL_DISTANCE = 2000;
const MAX_STATIONS = 30;
const MAX_LINES = 10;
const MAX_AREAS = 20;
export const MAX_AMENITIES = 20;
const MAX_PRICE = 100_000;
export const MAX_KEYWORD_LENGTH = 100;

export interface WebSearch {
  stations: number[];
  lines: string[];
  /** Regions and towns: a room near a chosen station or in a chosen area fits. */
  areas: number[];
  /** Words that must all be in the title, the town or a station near. */
  keywords: string | null;
  distance: number | null;
  /** A postal code to search near, and how far. */
  postal: string | null;
  within: number | null;
  basis: (typeof PRICE_BASES)[number] | null;
  min: number | null;
  max: number | null;
  maxDeposit: number | null;
  arrangements: string[];
  propertyTypes: string[];
  roomTypes: string[];
  cooking: string[];
  bathrooms: string[];
  furnishing: string[];
  beds: string[];
  smoking: string[];
  visitors: string[];
  pets: string[];
  advertiserTypes: string[];
  /** How many people move in, and the most the ad may allow in all. */
  people: number | null;
  sharing: number | null;
  ownerStaying: (typeof YES_NO)[number] | null;
  forGender: (typeof GENDERS)[number] | null;
  contactVerified: boolean;
  couplesWelcome: boolean;
  hasPhotos: boolean;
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

/** Typed words. The API refuses control characters and more than 100 characters. */
function words(value: string | undefined): string | null {
  const clean = (value ?? '').replace(/\p{Cc}/gu, ' ').trim().slice(0, MAX_KEYWORD_LENGTH).trim();
  return clean === '' ? null : clean;
}

function people(value: string | undefined): number | null {
  return value !== undefined && /^[1-9]$/.test(value) && Number(value) <= MAX_PEOPLE ? Number(value) : null;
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
  const hasStations = stations.length > 0 || lines.length > 0;
  const distanceRaw = Number(first(params, 'distance'));
  const distance = hasStations && (DISTANCES as readonly number[]).includes(distanceRaw) ? distanceRaw : null;
  const basis = oneOf(PRICE_BASES, first(params, 'basis'));
  let min = basis ? amount(first(params, 'min')) : null;
  let max = basis ? amount(first(params, 'max')) : null;
  if (min !== null && max !== null && min > max) {
    min = null;
    max = null;
  }

  const postalRaw = first(params, 'postal')?.replaceAll(' ', '');
  const postal = postalRaw !== undefined && /^\d{6}$/.test(postalRaw) ? postalRaw : null;
  const withinRaw = Number(first(params, 'within'));
  const sortRaw = oneOf(SORTS, first(params, 'sort')) ?? defaultSort({ postal });
  const sort =
    (sortRaw === 'nearest_mrt' && !hasStations) ||
    (sortRaw === 'nearest_point' && !postal) ||
    ((sortRaw === 'price_asc' || sortRaw === 'price_desc') && !basis)
      ? defaultSort({ postal })
      : sortRaw;
  const cursorRaw = first(params, 'cursor');
  return {
    stations,
    lines,
    areas: ids(params, 'area', MAX_AREAS),
    keywords: words(first(params, 'q')),
    distance,
    postal,
    within: postal && (POSTAL_DISTANCES as readonly number[]).includes(withinRaw) ? withinRaw : null,
    basis,
    min,
    max,
    maxDeposit: amount(first(params, 'maxDeposit')),
    arrangements: choices(ARRANGEMENTS, params, 'arrangement'),
    propertyTypes: choices(PROPERTY_TYPES, params, 'type'),
    roomTypes: choices(ROOM_TYPES, params, 'room'),
    cooking: choices(COOKING, params, 'cooking'),
    bathrooms: choices(BATHROOMS, params, 'bathroom'),
    furnishing: choices(FURNISHING, params, 'furnishing'),
    beds: choices(BEDS, params, 'bed'),
    smoking: choices(HOUSE_RULES, params, 'smoking'),
    visitors: choices(HOUSE_RULES, params, 'visitors'),
    pets: choices(HOUSE_RULES, params, 'pets'),
    advertiserTypes: choices(ADVERTISER_TYPES, params, 'advertiser'),
    people: people(first(params, 'people')),
    sharing: people(first(params, 'sharing')),
    ownerStaying: oneOf(YES_NO, first(params, 'ownerStaying')),
    forGender: oneOf(GENDERS, first(params, 'forGender')),
    contactVerified: first(params, 'verified') === '1',
    couplesWelcome: first(params, 'couples') === '1',
    hasPhotos: first(params, 'photos') === '1',
    amenities: ids(params, 'amenity', MAX_AMENITIES),
    noAgentFee: first(params, 'noAgentFee') === '1',
    moveIn: date(first(params, 'moveIn')),
    sort,
    cursor: cursorRaw !== undefined && /^[A-Za-z0-9_\-.~=+/]{1,1024}$/.test(cursorRaw) ? cursorRaw : null,
  };
}

/** The order when none was chosen: near a postal code, the nearest rooms first. */
export function defaultSort(search: Pick<WebSearch, 'postal'>): WebSearch['sort'] {
  return search.postal ? 'nearest_point' : 'best_match';
}

/** The SearchFilter v1 body for this search. A search near a postal code needs its `point`. */
export function toFilter(search: WebSearch, country: string, point: SearchPoint | null = null): Record<string, unknown> {
  const hasStations = search.stations.length > 0 || search.lines.length > 0;
  return {
    filterVersion: 1,
    country,
    ...((hasStations || search.areas.length > 0 || point) && {
      location: {
        ...(search.stations.length > 0 && { stations: search.stations }),
        ...(search.lines.length > 0 && { lines: search.lines }),
        ...(hasStations && { maxDistanceM: search.distance ?? DEFAULT_DISTANCE }),
        ...(search.areas.length > 0 && { areas: search.areas }),
        ...(point && {
          point: { lat: point.latitude, lng: point.longitude, radiusM: search.within ?? DEFAULT_POSTAL_DISTANCE, postalCode: point.postalCode },
        }),
      },
    }),
    ...(search.keywords && { keywords: search.keywords }),
    ...(search.basis && {
      price: { basis: search.basis, ...(search.min !== null && { min: search.min }), ...(search.max !== null && { max: search.max }) },
    }),
    ...(search.maxDeposit !== null && { maxDeposit: search.maxDeposit }),
    ...(search.noAgentFee && { noAgentFee: true }),
    ...(search.roomTypes.length > 0 && { roomTypes: search.roomTypes }),
    ...(search.arrangements.length > 0 && { arrangements: search.arrangements }),
    ...(search.propertyTypes.length > 0 && { propertyTypes: search.propertyTypes }),
    ...(search.cooking.length > 0 && { cooking: search.cooking }),
    ...(search.bathrooms.length > 0 && { bathroomTypes: search.bathrooms }),
    ...(search.furnishing.length > 0 && { furnishing: search.furnishing }),
    ...(search.beds.length > 0 && { bedTypes: search.beds }),
    ...(search.smoking.length > 0 && { smoking: search.smoking }),
    ...(search.visitors.length > 0 && { visitors: search.visitors }),
    ...(search.pets.length > 0 && { pets: search.pets }),
    ...(search.advertiserTypes.length > 0 && { advertiserTypes: search.advertiserTypes }),
    ...(search.people !== null && { groupSize: search.people }),
    ...(search.sharing !== null && { maxSharing: search.sharing }),
    ...(search.ownerStaying && { ownerStaying: search.ownerStaying }),
    ...(search.forGender && { forGender: search.forGender }),
    ...(search.contactVerified && { contactVerified: true }),
    ...(search.couplesWelcome && { couplesWelcome: true }),
    ...(search.hasPhotos && { hasPhotos: true }),
    ...(search.amenities.length > 0 && { requiredAmenities: search.amenities }),
    ...(search.moveIn && { availability: { moveIn: search.moveIn } }),
    sort: search.sort,
  };
}

/** The same places and order, without any filter. */
export function placesOnly(search: WebSearch): WebSearch {
  const { stations, lines, areas, distance, postal, within, sort } = search;
  const byPrice = sort === 'price_asc' || sort === 'price_desc'; // needs a price basis, which is a filter
  return { ...parseSearch({}), stations, lines, areas, distance, postal, within, sort: byPrice ? defaultSort({ postal }) : sort };
}

/** How many filters are in use, for the button that opens them; places, distances and order are not filters. */
export function filtersUsed(search: WebSearch): number {
  const { min, max, ...filters } = { ...search, stations: [], lines: [], areas: [], distance: null, postal: null, within: null, sort: null, cursor: null };
  // Lowest and highest price are one filter with what the price covers.
  return Object.values({ ...filters, basis: filters.basis ?? min ?? max }).filter((v) => (Array.isArray(v) ? v.length > 0 : v !== null && v !== false)).length;
}

/** The canonical query string (stable order, defaults left out), with an optional cursor. */
export function toQuery(search: WebSearch, cursor: string | null = null): string {
  const q = new URLSearchParams();
  search.stations.forEach((s) => q.append('station', String(s)));
  search.lines.forEach((l) => q.append('line', l));
  search.areas.forEach((a) => q.append('area', String(a)));
  if (search.keywords) q.set('q', search.keywords);
  if (search.distance !== null) q.set('distance', String(search.distance));
  if (search.postal) q.set('postal', search.postal);
  if (search.within !== null) q.set('within', String(search.within));
  if (search.basis) q.set('basis', search.basis);
  if (search.min !== null) q.set('min', String(search.min));
  if (search.max !== null) q.set('max', String(search.max));
  if (search.maxDeposit !== null) q.set('maxDeposit', String(search.maxDeposit));
  search.arrangements.forEach((v) => q.append('arrangement', v));
  search.propertyTypes.forEach((v) => q.append('type', v));
  search.roomTypes.forEach((v) => q.append('room', v));
  search.cooking.forEach((v) => q.append('cooking', v));
  search.bathrooms.forEach((v) => q.append('bathroom', v));
  search.furnishing.forEach((v) => q.append('furnishing', v));
  search.beds.forEach((v) => q.append('bed', v));
  search.smoking.forEach((v) => q.append('smoking', v));
  search.visitors.forEach((v) => q.append('visitors', v));
  search.pets.forEach((v) => q.append('pets', v));
  search.advertiserTypes.forEach((v) => q.append('advertiser', v));
  if (search.people !== null) q.set('people', String(search.people));
  if (search.sharing !== null) q.set('sharing', String(search.sharing));
  if (search.ownerStaying) q.set('ownerStaying', search.ownerStaying);
  if (search.forGender) q.set('forGender', search.forGender);
  if (search.contactVerified) q.set('verified', '1');
  if (search.couplesWelcome) q.set('couples', '1');
  if (search.hasPhotos) q.set('photos', '1');
  search.amenities.forEach((v) => q.append('amenity', String(v)));
  if (search.noAgentFee) q.set('noAgentFee', '1');
  if (search.moveIn) q.set('moveIn', search.moveIn);
  if (search.sort !== defaultSort(search)) q.set('sort', search.sort);
  if (cursor) q.set('cursor', cursor);
  const text = q.toString();
  return text === '' ? '' : `?${text}`;
}
