import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { LineDot } from '@/components/LineDot';
import { Notice, ResultList } from '@/components/Results';
import { dictionary, format } from '@/i18n/dictionary';
import { getLines, getStations, searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { showableItems } from '@/lib/price';
import { decimal, localized } from '@/lib/format';
import { isLang, type Lang } from '@/lib/languages';
import { parseSearch, toFilter, toQuery } from '@/lib/search-params';
import { alternates, robots, social } from '@/lib/seo';
import { stationSlugs } from '@/lib/slug';
import { stationKind } from '@/lib/stations';

type Props = { params: Promise<{ lang: string; slug: string }> };

async function load(lang: Lang, slug: string) {
  const [stations, lines] = await Promise.all([getStations(), getLines()]);
  if (!stations.ok) {
    throw new Error(`Stations unavailable: ${stations.error}`);
  }

  const station = stationSlugs(stations.data).get(slug);
  if (!station) {
    return null;
  }

  const kind = stationKind(station, lines.ok ? lines.data : []);
  const name = localized(station.name, lang) ?? `#${station.stationId}`;
  return { station, kind, name, lines: lines.ok ? lines.data : [] };
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang, slug } = await params;
  if (!isLang(lang)) return {};
  const found = await load(lang, slug);
  const d = dictionary(lang);
  if (!found) {
    return { title: d.notFoundTitle, robots: robots(readConfig(), 'hidden') };
  }

  const title = format(d.mrtStationTitle, { station: found.name, kind: found.kind });
  const description = format(d.metaStationDescription, { station: found.name, kind: found.kind });
  return {
    title,
    description,
    alternates: alternates(lang, `/mrt/${slug}`),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title, description, path: `/mrt/${slug}` }),
  };
}

export default async function StationPage({ params }: Props) {
  const { lang, slug } = await params;
  if (!isLang(lang)) notFound();
  const found = await load(lang, slug);
  if (!found) notFound();
  const { station, kind, name, lines } = found;
  const d = dictionary(lang);
  const config = readConfig();
  const search = parseSearch({ station: String(station.stationId), distance: String(config.stationPageDistanceM), sort: 'nearest_mrt' });
  const results = await searchListings(toFilter(search, config.country), lang, null, { counted: false });
  if (!results.ok) {
    // A 5xx, never an indexable landing page that shows an error (rate limits included, K-85).
    throw new Error(`Search unavailable: ${results.error}`);
  }

  const items = showableItems(results.data.items);

  const km = decimal(config.stationPageDistanceM / 1000);
  return (
    <div className="container">
      <h1>{format(d.mrtStationTitle, { station: name, kind })}</h1>
      <ul className="line-list" aria-label={d.mrtLines}>
        {station.lines.map((l) => {
          const line = lines.find((t) => t.code === l.lineCode);
          return (
            <li key={l.lineCode}>
              <LineDot colour={l.colour} /> <span className="code">{l.stationCode}</span> {line ? localized(line.name, lang) : l.lineCode}
            </li>
          );
        })}
        {station.interchange && <li className="tag">{d.mrtInterchange}</li>}
      </ul>
      <p className="lead">{format(d.mrtStationIntro, { station: name, km })}</p>
      {items.length === 0 ? (
        <Notice title={d.searchEmptyTitle} message={format(d.mrtNoRooms, { station: name })} />
      ) : (
        <ResultList items={items} lang={lang} d={d} />
      )}
      <p>
        <Link href={`/${lang}/search${toQuery(search)}`} className="button">
          {format(d.mrtSeeAll, { station: name })}
        </Link>
      </p>
    </div>
  );
}
