import { type Dictionary, format } from '@/i18n/dictionary';
import { date, decimal, isNow, kilometres, meters, money } from './format';

// Words for API values, as in the app's SearchLabels. Null means "not stated" (unknown, or a value this site does not
// know yet): pages show "Not stated", never a guess.

type Labeller = (d: Dictionary, value: string) => string | null;

const pick =
  (map: Record<string, keyof Dictionary>): Labeller =>
  (d, value) =>
    Object.hasOwn(map, value) ? d[map[value]!] : null;

export const roomType = pick({
  master: 'roomTypeMaster',
  common: 'roomTypeCommon',
  junior: 'roomTypeJunior',
  study: 'roomTypeStudy',
  studio: 'roomTypeStudio',
  utility: 'roomTypeUtility',
  other: 'roomTypeOther',
});

export const arrangement = pick({
  whole_room: 'arrangementWholeRoom',
  shared_room: 'arrangementSharedRoom',
  bed_space: 'arrangementBedSpace',
  entire_property: 'arrangementEntireProperty',
});

export const propertyType = pick({
  hdb: 'propertyHdb',
  condo: 'propertyCondo',
  apartment: 'propertyApartment',
  landed: 'propertyLanded',
  shophouse: 'propertyShophouse',
  other: 'propertyOther',
});

export const cooking = pick({ full: 'cookingFull', light: 'cookingLight', none: 'cookingNone' });
export const gender = pick({ male: 'genderMale', female: 'genderFemale', both: 'genderBoth' });
/** Said on a room's card only when it is not open to everybody. */
export const genderOnly = pick({ male: 'genderMaleOnly', female: 'genderFemaleOnly' });
export const couples = pick({ yes: 'couplesWelcome', no: 'couplesNot' });
export const aircon = pick({ any_time: 'airconAnyTime', limited_hours: 'airconLimitedHours' });
export const floor = pick({ low: 'floorLow', middle: 'floorMiddle', high: 'floorHigh' });
export const policy = pick({ allowed: 'valueAllowed', restricted: 'valueRestricted', not_allowed: 'valueNotAllowed' });
export const yesNo = pick({ yes: 'valueYes', no: 'valueNo' });
export const bathroom = pick({ attached: 'bathroomAttached', shared: 'bathroomShared' });
export const furnishing = pick({ full: 'furnishingFull', partial: 'furnishingPartial', none: 'furnishingNone' });
export const bed = pick({
  single: 'bedSingle',
  super_single: 'bedSuperSingle',
  queen: 'bedQueen',
  king: 'bedKing',
  bunk: 'bedBunk',
  none: 'bedNone',
});
export const basis = pick({ per_person: 'basisPerPerson', per_bed: 'basisPerBed', per_room: 'basisPerRoom', per_property: 'basisPerProperty' });
export const sort = pick({
  best_match: 'sortBestMatch',
  price_asc: 'sortPriceAsc',
  price_desc: 'sortPriceDesc',
  lowest_move_in: 'sortLowestMoveIn',
  nearest_mrt: 'sortNearestMrt',
  nearest_point: 'sortNearestPoint',
  latest: 'sortLatest',
});

const FLAT_ROOMS: Record<string, number> = { one_room: 1, two_room: 2, three_room: 3, four_room: 4, five_room: 5 };

export function flatType(d: Dictionary, value: string): string | null {
  if (value in FLAT_ROOMS) {
    return format(d.flatRooms, { count: FLAT_ROOMS[value]! });
  }

  return value === 'executive' ? d.flatExecutive : value === 'jumbo' ? d.flatJumbo : null;
}

export const advertiserType = pick({ owner: 'advertiserTypeOwner', authorised_tenant: 'advertiserTypeTenant', agent: 'advertiserTypeAgent' });

/** "About 450 m (straight line)" or "About 1.3 km (straight line)". */
export function distance(d: Dictionary, metres: number): string {
  return metres < 1000
    ? format(d.distanceMeters, { meters: meters(metres) })
    : format(d.distanceKilometres, { kilometres: kilometres(metres) });
}

/** "About 900 m from 560123" or "About 1.4 km from 560123". */
export function fromPostalCode(d: Dictionary, metres: number, code: string): string {
  return metres < 1000
    ? format(d.postalDistanceMeters, { meters: meters(metres), code })
    : format(d.postalDistanceKilometres, { km: kilometres(metres), code });
}

/** A search distance choice: "Within 800 m", "Within 1.5 km", "Any (up to 2 km)". */
export function distanceChoice(d: Dictionary, metres: number): string {
  if (metres >= 2000) {
    return format(d.searchDistanceAny, { km: decimal(2) });
  }

  return metres < 1000 ? format(d.searchDistanceMeters, { meters: meters(metres) }) : format(d.searchDistanceKilometres, { km: decimal(metres / 1000) });
}

export function deposit(d: Dictionary, status: string, amount: number | null, currency: string, months: number | null): string | null {
  if (status === 'none') return d.valueNone;
  if (status !== 'required') return null;
  if (amount !== null) return money(amount, currency);
  if (months === null) return null;
  return months === 1 ? d.depositOneMonth : format(d.depositMonths, { months: decimal(months) });
}

export function agentFee(d: Dictionary, status: string, amount: number | null, currency: string): string | null {
  if (status === 'none') return d.valueNone;
  return status === 'required' && amount !== null ? money(amount, currency) : null;
}

export function utilities(d: Dictionary, status: string, amount: number | null, currency: string): string | null {
  if (status === 'included') return d.utilitiesIncluded;
  if (status !== 'separate') return null;
  return amount !== null ? format(d.utilitiesSeparateAmount, { amount: money(amount, currency) }) : d.utilitiesSeparate;
}

/** "Available from Jan 15, 2027", or "Available now" once that day has come. */
export const available = (d: Dictionary, lang: 'my' | 'en', from: string): string =>
  isNow(from) ? d.availableNow : format(d.listingAvailable, { date: date(from, lang) });

/** Lease length. Plural forms are not in the shared strings, so this builds them (as the app's ICU messages do). */
export function lease(d: Dictionary, lang: 'my' | 'en', min: number | null, max: number | null): string | null {
  const atLeast = (n: number) => (lang === 'my' ? `အနည်းဆုံး ${n} လ` : n === 1 ? 'At least 1 month' : `At least ${n} months`);
  const upTo = (n: number) => (lang === 'my' ? `အများဆုံး ${n} လ` : n === 1 ? 'Up to 1 month' : `Up to ${n} months`);
  if (min === null && max === null) return null;
  if (max === null) return atLeast(min!);
  if (min === null) return upTo(max);
  return min === max ? atLeast(min) : format(d.leaseRange, { min, max });
}

/** `text`, a sentence with the date of `at`, with how long ago that was in its first seven days; older ads show the date alone. */
export function withAge(d: Dictionary, text: string, at: string, now = Date.now()): string {
  const hours = Math.floor((now - Date.parse(at)) / 3_600_000);
  if (!(hours >= 0 && hours < 7 * 24)) {
    return text;
  }

  const ago = hours === 0 ? d.agoNow : hours < 24 ? format(d.agoHours, { count: hours }) : format(d.agoDays, { count: Math.floor(hours / 24) });
  return `${text} (${ago})`;
}
