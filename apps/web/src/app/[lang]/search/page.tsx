import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound, redirect } from 'next/navigation';
import { PostBanner } from '@/components/PostBanner';
import { failureMessage, Notice, ResultList } from '@/components/Results';
import { SearchForm } from '@/components/SearchForm';
import { stationLabel } from '@/lib/choices';
import { type Dictionary, dictionary, format } from '@/i18n/dictionary';
import { type ApiFailure, type ApiResult, findSearchPoint, getAmenities, getAreas, getStations, searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { showableItems } from '@/lib/price';
import { isLang, type Lang } from '@/lib/languages';
import { parseSearch, type RawParams, toFilter, toQuery, type WebSearch } from '@/lib/search-params';
import { resolvePlace, withPlace } from '@/lib/place';
import { alternates, robots } from '@/lib/seo';
import type { SearchPage, SearchPoint, Station } from '@/lib/types';

type Props = { params: Promise<{ lang: string }>; searchParams: Promise<RawParams> };

export async function generateMetadata({ params, searchParams }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const search = parseSearch(await searchParams);
  return {
    title: dictionary(lang).metaSearchTitle,
    alternates: alternates(lang, `/search${toQuery(search)}`),
    // Result pages are never indexed (their links are followed); MRT pages are the indexable searches.
    robots: robots(readConfig(), 'search'),
  };
}

/** Near a postal code, its point comes first: without it there is no search (never one that leaves the code out). */
async function find(search: WebSearch, country: string, lang: Lang): Promise<{ point: ApiResult<SearchPoint | null>; results: ApiResult<SearchPage> }> {
  const point: ApiResult<SearchPoint | null> = search.postal ? await findSearchPoint(search.postal) : { ok: true, data: null };
  return { point, results: point.ok ? await searchListings(toFilter(search, country, point.data), lang, search.cursor) : point };
}

function postalMessage(d: Dictionary, error: ApiFailure): string {
  return error === 'not_found' || error === 'invalid' ? d.postalNotFound : error === 'unavailable' ? d.postalSearchUnavailable : failureMessage(d, error);
}

/** The one place searched near, or null: with several, or an area, "near" would not be true. */
function placeName(search: WebSearch, stations: Station[], lang: Lang): string | null {
  if (search.lines.length > 0 || search.areas.length > 0 || search.stations.length + (search.postal ? 1 : 0) !== 1) {
    return null;
  }

  const station = stations.find((s) => s.stationId === search.stations[0]);
  return search.postal ?? (station ? stationLabel(station, lang) : null);
}

export default async function SearchResults({ params, searchParams }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const config = readConfig();
  const raw = await searchParams;
  const typed = [raw.place ?? []].flat()[0];
  if (typed !== undefined) {
    // From the search bar: to the address of that search, so that links, pages and languages need only one form of it.
    const [stations, areas] = await Promise.all([getStations(), getAreas()]);
    const place = resolvePlace(typed, stations.ok ? stations.data : [], areas.ok ? areas.data : [], { my: dictionary('my'), en: dictionary('en') });
    redirect(`/${lang}/search${toQuery(parseSearch(withPlace(raw, place)))}`);
  }

  const search = parseSearch(raw);
  const [stations, areas, amenities, { point, results }] = await Promise.all([
    getStations(),
    getAreas(),
    getAmenities(),
    find(search, config.country, lang),
  ]);
  const list = stations.ok ? stations.data : [];
  const items = results.ok ? showableItems(results.data.items) : [];
  const heading = placeName(search, list, lang);
  const firstPage = `/${lang}/search${toQuery(search)}`;
  return (
    <>
      <div className="search-top">
        <div className="container">
          <SearchForm key={firstPage} lang={lang} d={d} stations={list} areas={areas.ok ? areas.data : []} search={search} amenities={amenities} />
        </div>
      </div>
      <div className="container">
        <h1>{heading ? format(d.searchHeadingNear, { station: heading }) : d.searchHeading}</h1>
        {/* The filters are closed: without this line nobody would see that only rooms with these words are shown. */}
        {search.keywords && (
          <p>
            <Link
              className="tag words"
              href={`/${lang}/search${toQuery({ ...search, keywords: null })}`}
              aria-label={format(d.searchRemoveLocation, { name: `“${search.keywords}”` })}
            >
              “{search.keywords}” <span aria-hidden="true">✕</span>
            </Link>
          </p>
        )}
        {!point.ok && <Notice title={d.postalCodeLabel} message={postalMessage(d, point.error)} />}
        {!point.ok ? null : !results.ok ? (
          <Notice
            title={results.error === 'stale_cursor' ? d.resultsChanged : d.errorServerTitle}
            message={failureMessage(d, results.error)}
            action={results.error === 'stale_cursor' ? { href: firstPage, label: d.searchAgain } : undefined}
          />
        ) : items.length === 0 && !results.data.nextCursor ? (
          <Notice title={d.searchEmptyTitle} message={d.searchEmptyMessage} action={{ href: `/${lang}/search`, label: d.searchClearFilters }} />
        ) : (
          <>
            <ResultList items={items} lang={lang} d={d} near={search.postal} />
            <PostBanner lang={lang} d={d} />
            <nav className="pager" aria-label={d.searchHeading}>
              {search.cursor && <Link href={firstPage}>{d.searchFirstPage}</Link>}
              {results.data.nextCursor ? (
                <Link href={`/${lang}/search${toQuery(search, results.data.nextCursor)}`} rel="next nofollow">
                  {d.searchMore} →
                </Link>
              ) : (
                <p className="muted">{d.resultsEnd}</p>
              )}
            </nav>
          </>
        )}
      </div>
    </>
  );
}
