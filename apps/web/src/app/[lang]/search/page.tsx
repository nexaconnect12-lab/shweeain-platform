import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { failureMessage, Notice, ResultList } from '@/components/Results';
import { SearchForm, stationLabel } from '@/components/SearchForm';
import { dictionary, format } from '@/i18n/dictionary';
import { getAmenities, getAreas, getStations, searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { showableItems } from '@/lib/price';
import { isLang } from '@/lib/languages';
import { parseSearch, type RawParams, toFilter, toQuery } from '@/lib/search-params';
import { alternates, robots } from '@/lib/seo';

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

export default async function SearchPage({ params, searchParams }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const config = readConfig();
  const search = parseSearch(await searchParams);
  const [stations, areas, amenities, results] = await Promise.all([
    getStations(),
    getAreas(),
    getAmenities(),
    searchListings(toFilter(search, config.country), lang, search.cursor),
  ]);
  const list = stations.ok ? stations.data : [];
  const items = results.ok ? showableItems(results.data.items) : [];
  const only = search.stations.length === 1 && search.lines.length === 0 && search.areas.length === 0 ? list.find((s) => s.stationId === search.stations[0]) : undefined;
  const heading = only ? format(d.searchHeadingNear, { station: stationLabel(only, lang) }) : d.searchHeading;
  const firstPage = `/${lang}/search${toQuery(search)}`;
  return (
    <div className="container">
      <h1>{heading}</h1>
      <details className="filters" open={!results.ok || items.length === 0 ? true : undefined}>
        <summary>{d.searchFilters}</summary>
        <SearchForm lang={lang} d={d} stations={list} areas={areas.ok ? areas.data : []} search={search} amenities={amenities} />
      </details>
      {!results.ok ? (
        <Notice
          title={results.error === 'stale_cursor' ? d.resultsChanged : d.errorServerTitle}
          message={failureMessage(d, results.error)}
          action={results.error === 'stale_cursor' ? { href: firstPage, label: d.searchAgain } : undefined}
        />
      ) : items.length === 0 && !results.data.nextCursor ? (
        <Notice title={d.searchEmptyTitle} message={d.searchEmptyMessage} action={{ href: `/${lang}/search`, label: d.searchClearFilters }} />
      ) : (
        <>
          <ResultList items={items} lang={lang} d={d} />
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
  );
}
