// The API shapes the site reads (Search.Api and Core.Api, API_DESIGN §7 and §8). Unknown values are null or
// "unknown", never 0 or false.

export interface Text {
  my: string | null;
  en: string | null;
}

/** Hidden amenities (`active: false`) are still named on ads that carry them, but not offered. */
export interface AmenityGroup {
  key: string;
  name: Text;
  amenities: { id: number; name: Text; active: boolean }[];
}

export interface StationLine {
  lineCode: string;
  stationCode: string;
  colour: string | null;
}

export interface Station {
  stationId: number;
  name: Text;
  lines: StationLine[];
  interchange: boolean;
}

/** A region, or a town that names its region in `parentId`. */
export interface Area {
  areaId: number;
  parentId: number | null;
  name: Text;
}

export interface TransitLine {
  code: string;
  transportType: string;
  colour: string;
  name: Text;
}

export interface Money {
  amount: string;
  currency: string;
}

export interface SearchItem {
  listingId: string;
  title: Text;
  propertyType: string;
  flatType: string;
  arrangement: string;
  roomTypes: string[];
  price: { amount: string; currency: string; basis: string; period: string };
  deposit: { status: string; amount: Money | null; amountDerived: boolean };
  agentFee: { status: string; amount: Money | null };
  utilities: string;
  /** `forGender` is missing from a Search service older than migration OfferGender. */
  houseRules?: { forGender?: string };
  lease: { availableFrom: string; minMonths: number | null; maxMonths: number | null; termsStated: boolean };
  advertiserType: string;
  contactVerified: boolean;
  /** Null when the ad has no photos. */
  coverPhotoId: string | null;
  /** All photos, cover first. Missing from a Search service older than migration ListingPhotoIds. */
  photoIds?: string[];
  nearestStation: {
    stationId: number;
    name: Text;
    codes: string[];
    lineColours: (string | null)[];
    /** Null when the ad names only the town. */
    distanceM: number | null;
    straightLine: boolean;
  } | null;
  /** Straight line to the searched postal code, rounded by the API; missing or null in other searches. */
  distanceFromPointM?: number | null;
  /** When it was posted, or posted again. */
  listedAt?: string | null;
}

/** The approximate point of a postal code. */
export interface SearchPoint {
  postalCode: string;
  latitude: number;
  longitude: number;
}

export interface SearchPage {
  items: SearchItem[];
  nextCursor: string | null;
  sort: string;
}

export interface Listing {
  id: string;
  countryCode: string;
  state: string;
  title: Text;
  description: Text;
  propertyType: string;
  flatType: string;
  floorAreaSqm: number | null;
  /** Missing or "unknown" when the ad does not say, like couples and aircon below. */
  floorLevel?: string;
  ownerStaying: string;
  arrangement: string;
  rooms: { roomType: string; bathroomType: string; bedType: string; furnishing: string; maxOccupancy: number | null }[];
  price: { amount: number; currency: string; basis: string; period: string };
  deposit: { status: string; amount: number | null; months: number | null };
  agentFee: { status: string; amount: number | null };
  utilities: { status: string; amount: number | null };
  occupancy: { max: number | null; current: number | null; available: number | null };
  lease: { availableFrom: string; minMonths: number | null; maxMonths: number | null };
  houseRules: { cooking: string; smoking: string; visitors: string; pets: string; /** Missing or "unknown" when the ad does not say. */ forGender?: string; couples?: string; aircon?: string };
  /** Only what the advertiser ticked; anything else is not stated, never "no". */
  amenityIds: number[];
  /** Street and building are null for a home that may be one household's own (landed house, shophouse, other); then the town stands for them (K-33). */
  address: { street: string | null; building: string | null; town?: Text | null };
  advertiser: { type: string; ceaNumber: string | null; ceaNumberStatus: string | null; contactVerified: boolean; /** Kinds the ad really shows in the app. */ contacts?: string[] } | null;
  publishedAt: string | null;
  repostedAt?: string | null;
  availabilityConfirmedAt: string | null;
  /** The number people name the ad by. */
  number?: number;
  /** Null while there are only a few. */
  views?: number | null;
  /** In the advertiser's order; the first is the cover. */
  photos: { id: string }[];
}

export interface SitemapPage {
  items: { listingId: string; updatedAt: string }[];
  page: number;
  pageCount: number;
  pageSize: number;
}
