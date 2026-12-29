import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { LineDot } from '@/components/LineDot';
import { SearchForm } from '@/components/SearchForm';
import { dictionary } from '@/i18n/dictionary';
import { getAreas, getStations } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { localized } from '@/lib/format';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';
import { slugFor, stationSlugs } from '@/lib/slug';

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
  const [stations, areas] = await Promise.all([getStations(), getAreas()]);
  const list = stations.ok ? stations.data : [];
  const slugs = stationSlugs(list);
  const interchanges = list
    .filter((s) => s.interchange)
    .sort((a, b) => (localized(a.name, lang) ?? '').localeCompare(localized(b.name, lang) ?? '', lang));
  return (
    <div className="container">
      <section className="hero">
        <h1>{d.siteTagline}</h1>
        <p className="lead">{d.homeIntro}</p>
        <SearchForm lang={lang} d={d} stations={list} areas={areas.ok ? areas.data : []} />
      </section>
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
  );
}
