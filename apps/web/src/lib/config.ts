// Runtime configuration from environment variables (read per request on the server, never inlined into browser code).

export interface SiteConfig {
  /** API base address, without a trailing slash, or null when not configured. */
  apiUrl: string | null;
  /** The public site origin, without a trailing slash. */
  siteUrl: string;
  /** True only when indexing is allowed and the site has a public https address (D-02). */
  indexable: boolean;
  country: string;
  cacheSeconds: number;
  /** Most API answers kept in memory at once. */
  cacheEntries: number;
  directoryCacheSeconds: number;
  /** How long the point of a postal code is kept: it does not move, and each question counts towards a daily limit. */
  postalCacheSeconds: number;
  stationPageDistanceM: number;
  /** Reverse proxies in front of the site that add to `X-Forwarded-For`. 0: the header is ignored and visitors stay unknown. */
  trustedProxyHops: number;
  /** Pages one visitor may open in a minute; 0: no limit. Works only with `trustedProxyHops`. */
  pagesPerMinute: number;
  /** Photos and requests a page makes by itself, for one visitor in a minute; 0: no limit. */
  backgroundPerMinute: number;
  https: boolean;
  /** Where people without the app ask for deletion; null until the owner chooses an address. */
  privacyContact: string | null;
  /** Who runs the site, as the privacy notice names them. Set on the server only, never in the code. */
  operatorName: string | null;
  /** The same periods as Core.Api's Profile:DeletionGraceDays and Profile:DeletionHoldMaxDays. */
  deletionGraceDays: number;
  deletionMaxDays: number;
}

type Env = Record<string, string | undefined>;

/** Search distances the API accepts (Search:Location:DistanceOptionsMeters plus the 2 km maximum, K-65). */
export const DISTANCES = [250, 500, 800, 1000, 1500, 2000] as const;

/** Distances from a postal code, as in the app; the API accepts up to Search:Location:MaxPointRadiusMeters. */
export const POSTAL_DISTANCES = [1000, 2000, 3000, 5000] as const;

function origin(value: string | undefined, fallback: string): string {
  try {
    const url = new URL(value && value.trim() !== '' ? value : fallback);
    if (url.protocol !== 'http:' && url.protocol !== 'https:') {
      return fallback;
    }

    return url.origin;
  } catch {
    return fallback;
  }
}

function integer(value: string | undefined, fallback: number, min: number, max: number): number {
  if (value === undefined || !/^\d+$/.test(value)) {
    return fallback;
  }

  const n = Number(value);
  return n >= min && n <= max ? n : fallback;
}

function isLocalHost(hostname: string): boolean {
  return hostname === 'localhost' || hostname === '127.0.0.1' || hostname === '[::1]' || hostname.endsWith('.localhost') || hostname.endsWith('.test');
}

/** The privacy notice and the terms of use must say who runs the site and where to write. Without both there is no page and no link. */
export function hasPrivacyNotice(config: SiteConfig): boolean {
  return config.operatorName !== null && config.privacyContact !== null;
}

export function readConfig(env: Env = process.env): SiteConfig {
  const siteUrl = origin(env.SHWEEAIN_SITE_URL, 'http://localhost:3000');
  const site = new URL(siteUrl);
  const https = site.protocol === 'https:';
  const apiRaw = env.SHWEEAIN_API_URL?.trim();
  let apiUrl: string | null = null;
  if (apiRaw) {
    try {
      const api = new URL(apiRaw);
      if (api.protocol === 'http:' || api.protocol === 'https:') {
        apiUrl = api.href.replace(/\/+$/, '');
      }
    } catch {
      apiUrl = null;
    }
  }

  const country = (env.SHWEEAIN_COUNTRY ?? 'SG').trim();
  const contact = (env.SHWEEAIN_PRIVACY_CONTACT ?? '').trim();
  const operator = (env.SHWEEAIN_OPERATOR_NAME ?? '').trim();
  const graceDays = integer(env.SHWEEAIN_DELETION_GRACE_DAYS, 14, 0, 30);
  const distance = integer(env.SHWEEAIN_STATION_PAGE_DISTANCE_M, 1000, 0, 100_000);
  return {
    apiUrl,
    siteUrl,
    indexable: env.SHWEEAIN_SITE_INDEXING === 'allow' && https && !isLocalHost(site.hostname),
    country: /^[A-Z]{2}$/.test(country) ? country : 'SG',
    cacheSeconds: integer(env.SHWEEAIN_CACHE_SECONDS, 60, 0, 86_400),
    cacheEntries: integer(env.SHWEEAIN_CACHE_ENTRIES, 500, 0, 100_000),
    directoryCacheSeconds: integer(env.SHWEEAIN_DIRECTORY_CACHE_SECONDS, 3600, 0, 604_800),
    postalCacheSeconds: integer(env.SHWEEAIN_POSTAL_CACHE_SECONDS, 86_400, 0, 604_800),
    stationPageDistanceM: (DISTANCES as readonly number[]).includes(distance) ? distance : 1000,
    trustedProxyHops: integer(env.SHWEEAIN_TRUSTED_PROXY_HOPS, 0, 0, 5),
    pagesPerMinute: integer(env.SHWEEAIN_PAGES_PER_MINUTE, 120, 0, 100_000),
    backgroundPerMinute: integer(env.SHWEEAIN_BACKGROUND_PER_MINUTE, 600, 0, 100_000),
    https,
    privacyContact: /^[A-Za-z0-9._+-]{1,64}@[A-Za-z0-9-]{1,63}(\.[A-Za-z0-9-]{1,63})+$/.test(contact) ? contact : null,
    operatorName: /^[^\p{Cc}<>{}]{2,120}$/u.test(operator) && operator !== 'CHANGE_ME' ? operator : null,
    deletionGraceDays: graceDays,
    deletionMaxDays: Math.max(graceDays, integer(env.SHWEEAIN_DELETION_MAX_DAYS, 30, 0, 30)),
  };
}
