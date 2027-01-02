import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { LineDot } from '@/components/LineDot';
import { PostBanner } from '@/components/PostBanner';
import { ResultList } from '@/components/Results';
import { SearchBar } from '@/components/SearchBar';
import { dictionary } from '@/i18n/dictionary';
import { getAreas, getStations, searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { localized } from '@/lib/format';
import { isLang } from '@/lib/languages';
import { showableItems } from '@/lib/price';
import { parseSearch, toFilter, toQuery } from '@/lib/search-params';
import { alternates, robots, social } from '@/lib/seo';
import { slugFor, stationSlugs } from '@/lib/slug';

const NEWEST_ROOMS = 6;

type Props = { params: Promise<{ lang: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const d = dictionary(lang);
  return {
    title: { absolute: d.metaHomeTitle },
    description: d.metaHomeDescription,
    alternates: alternates(lang, ''),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: d.metaHomeTitle, description: d.metaHomeDescription, path: '' }),
  };
}

export default async function Home({ params }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const latest = parseSearch({ sort: 'latest' });
  const [stations, areas, newest] = await Promise.all([
    getStations(),
    getAreas(),
    searchListings(toFilter(latest, readConfig().country), lang, null, { pageSize: NEWEST_ROOMS, counted: false }),
  ]);
  const rooms = newest.ok ? showableItems(newest.data.items) : [];
  const list = stations.ok ? stations.data : [];
  const slugs = stationSlugs(list);
  const interchanges = list
    .filter((s) => s.interchange)
    .sort((a, b) => (localized(a.name, lang) ?? '').localeCompare(localized(b.name, lang) ?? '', lang));
  return (
    <>
      <section className="hero">
        <div className="hero-picture">
          <div className="container">
            <h1>{d.siteTagline}</h1>
          </div>
        </div>
        <form action={`/${lang}/search`} method="get" className="container">
          <SearchBar lang={lang} d={d} stations={list} areas={areas.ok ? areas.data : []} />
        </form>
      </section>
      <div className="container">
        {rooms.length > 0 && (
          <section aria-labelledby="newest">
            <h2 id="newest">{d.homeNewestTitle}</h2>
            <ResultList items={rooms} lang={lang} d={d} />
            <p>
              <Link href={`/${lang}/search${toQuery(latest)}`} className="button secondary">
                {d.homeSeeAll}
              </Link>
            </p>
          </section>
        )}
        <PostBanner lang={lang} d={d} />
        <section aria-labelledby="browse">
          <h2 id="browse">{d.homeBrowseMrt}</h2>
          {interchanges.length > 0 && (
            <>
              <h3>{d.homeInterchanges}</h3>
              <ul className="station-grid">
                {interchanges.map((s) => {
                  const slug = slugFor(slugs, s.stationId);
                  return slug ? (
                    <li key={s.stationId}>
                      <Link href={`/${lang}/mrt/${slug}`} prefetch={false}>
                        {s.lines.map((l) => (
                          <LineDot key={l.lineCode} colour={l.colour} />
                        ))}{' '}
                        {localized(s.name, lang)}
                      </Link>
                    </li>
                  ) : null;
                })}
              </ul>
            </>
          )}
          <p>
            <Link href={`/${lang}/mrt`}>{d.homeAllStations} →</Link>
          </p>
        </section>
      </div>
    </>
  );
}
