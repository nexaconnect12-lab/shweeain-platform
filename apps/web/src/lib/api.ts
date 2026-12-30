import { cache } from 'react';
import { TtlCache } from './cache';
import { readConfig } from './config';
import type { Lang } from './languages';
import { visitorHeaders } from './visitor';
import type { AmenityGroup, Area, Listing, SearchItem, SearchPage, SearchPoint, SitemapPage, Station, TransitLine } from './types';

// Server-side calls to the ShweEain API (through the gateway). Answers are cached in this server's memory (TtlCache:
// hard expiry, bounded size) for SHWEEAIN_CACHE_SECONDS, so that crawlers and visitors do not each cost an API call.
// Each call names the visitor it is made for, so the API's limits count visitors one by one (visitor.ts, K-85). The
// Next.js fetch cache is not used (it serves stale copies, see cache.ts).

export type ApiFailure = 'not_found' | 'gone' | 'invalid' | 'stale_cursor' | 'rate_limited' | 'unavailable' | 'not_configured';
/** `areaId`: the area an ended ad was in, when the API says it. */
export type ApiResult<T> = { ok: true; data: T } | { ok: false; error: ApiFailure; areaId?: number };

const TIMEOUT_MS = 8000;
let shared: TtlCache | null = null;

function apiCache(): TtlCache {
  shared ??= new TtlCache(readConfig().cacheEntries);
  return shared;
}

/** Successful answers and definite "not found" / "gone" answers are cached; failures are not. */
function keep(result: ApiResult<unknown>): boolean {
  return result.ok || result.error === 'not_found' || result.error === 'gone';
}

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

async function problemOf(response: Response): Promise<{ code?: unknown; areaId?: unknown } | null> {
  return (await response.json().catch(() => null)) as { code?: unknown; areaId?: unknown } | null;
}

async function problemCode(response: Response): Promise<string | undefined> {
  const problem = await problemOf(response);
  return typeof problem?.code === 'string' ? problem.code : undefined;
}

async function call<T>(path: string, init: { method?: 'GET' | 'POST'; body?: unknown; lang?: Lang; revalidate: number }): Promise<ApiResult<T>> {
  const key = JSON.stringify([init.method ?? 'GET', path, init.lang ?? null, init.body ?? null]);
  let own = false;
  const load = () => {
    own = true;
    return send<T>(path, init);
  };
  const result = await apiCache().get(key, init.revalidate, load, keep);
  // Visitors asking the same at the same moment share one call. If its visitor is over the limit, the others ask themselves.
  return !own && !result.ok && result.error === 'rate_limited' ? send<T>(path, init) : result;
}

async function send<T>(path: string, init: { method?: 'GET' | 'POST'; body?: unknown; lang?: Lang }): Promise<ApiResult<T>> {
  const { apiUrl } = readConfig();
  if (!apiUrl) {
    return { ok: false, error: 'not_configured' };
  }

  const visitor = await visitorHeaders();
  let response: Response;
  try {
    response = await fetch(`${apiUrl}${path}`, {
      method: init.method ?? 'GET',
      headers: {
        Accept: 'application/json',
        ...visitor,
        ...(init.lang && { 'Accept-Language': init.lang }),
        ...(init.body !== undefined && { 'Content-Type': 'application/json' }),
      },
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      redirect: 'error',
      signal: AbortSignal.timeout(TIMEOUT_MS),
      cache: 'no-store',
    });
  } catch {
    return { ok: false, error: 'unavailable' };
  }

  if (response.ok) {
    try {
      return { ok: true, data: (await response.json()) as T };
    } catch {
      return { ok: false, error: 'unavailable' };
    }
  }

  switch (response.status) {
    case 404:
      return { ok: false, error: 'not_found' };
    case 410: {
      const areaId = (await problemOf(response))?.areaId;
      return typeof areaId === 'number' && Number.isInteger(areaId) ? { ok: false, error: 'gone', areaId } : { ok: false, error: 'gone' };
    }
    case 429:
      return { ok: false, error: 'rate_limited' };
    // 409 search.stale_cursor (expired or the results changed) and 400 search.invalid_cursor (a cursor from another
    // search or edited by hand) both mean: start again from the first page.
    case 409:
      return { ok: false, error: (await problemCode(response)) === 'search.stale_cursor' ? 'stale_cursor' : 'invalid' };
    case 400:
      return { ok: false, error: (await problemCode(response)) === 'search.invalid_cursor' ? 'stale_cursor' : 'invalid' };
    default:
      return { ok: false, error: 'unavailable' };
  }
}

/** `counted: false` for pages that search by themselves (also for crawlers): not someone's search in the statistics (ADR-0024). */
export function searchListings(filter: Record<string, unknown>, lang: Lang, cursor: string | null, { pageSize = 20, counted = true } = {}): Promise<ApiResult<SearchPage>> {
  const query = new URLSearchParams({ pageSize: String(pageSize) });
  if (cursor) {
    query.set('cursor', cursor);
  }

  if (!counted) {
    query.set('counted', 'false');
  }

  return call<SearchPage>(`/search/v1/listings?${query}`, { method: 'POST', body: filter, lang, revalidate: readConfig().cacheSeconds });
}

/** One listing, once per request (the page and its metadata share it). Not a UUID → not found without a call. */
export const getListing = cache(async (id: string): Promise<ApiResult<Listing>> => {
  if (!UUID.test(id)) {
    return { ok: false, error: 'not_found' };
  }

  return call<Listing>(`/listings/v1/listings/${id.toLowerCase()}`, { revalidate: readConfig().cacheSeconds });
});

/** An ad as search shows it, with its nearest station; an ad search does not show (yet) is not found. */
export function getResultCard(id: string): Promise<ApiResult<SearchItem>> {
  return call<SearchItem>(`/search/v1/listings/${id}`, { revalidate: readConfig().cacheSeconds });
}

export const getStations = cache(async (): Promise<ApiResult<Station[]>> => {
  const config = readConfig();
  const result = await call<{ items: Station[] }>(`/search/v1/transit/directory?country=${config.country}`, { revalidate: config.directoryCacheSeconds });
  return result.ok ? { ok: true, data: result.data.items } : result;
});

export const getAreas = cache(async (): Promise<ApiResult<Area[]>> => {
  const config = readConfig();
  const result = await call<{ items: Area[] }>(`/search/v1/areas?country=${config.country}`, { revalidate: config.directoryCacheSeconds });
  return result.ok ? { ok: true, data: result.data.items } : result;
});

export const getLines = cache(async (): Promise<ApiResult<TransitLine[]>> => {
  const config = readConfig();
  const result = await call<{ items: TransitLine[] }>(`/search/v1/transit/lines?country=${config.country}`, { revalidate: config.directoryCacheSeconds });
  return result.ok ? { ok: true, data: result.data.items } : result;
});

export const getAmenities = cache(async (): Promise<ApiResult<AmenityGroup[]>> => {
  const result = await call<{ groups: AmenityGroup[] }>('/listings/v1/amenities', { revalidate: readConfig().directoryCacheSeconds });
  return result.ok ? { ok: true, data: result.data.groups } : result;
});

export function findSearchPoint(postalCode: string): Promise<ApiResult<SearchPoint>> {
  const config = readConfig();
  return call<SearchPoint>('/location/v1/search-points', { method: 'POST', body: { country: config.country, postalCode }, revalidate: config.postalCacheSeconds });
}

export function getSitemapPage(page: number): Promise<ApiResult<SitemapPage>> {
  const config = readConfig();
  return call<SitemapPage>(`/search/v1/sitemap/listings?country=${config.country}&page=${page}`, { revalidate: config.cacheSeconds });
}
