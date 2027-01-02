import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { LineDot } from '@/components/LineDot';
import { dictionary, format } from '@/i18n/dictionary';
import { getLines, getStations } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { decimal, localized } from '@/lib/format';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';
import { slugFor, stationSlugs } from '@/lib/slug';
import { stationsByLine } from '@/lib/stations';

type Props = { params: Promise<{ lang: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const d = dictionary(lang);
  return {
    title: d.mrtIndexTitle,
    description: d.metaMrtIndexDescription,
    alternates: alternates(lang, '/mrt'),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: d.mrtIndexTitle, description: d.metaMrtIndexDescription, path: '/mrt' }),
  };
}

export default async function MrtIndex({ params }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const config = readConfig();
  const [stations, lines] = await Promise.all([getStations(), getLines()]);
  if (!stations.ok) {
    throw new Error(`Stations unavailable: ${stations.error}`);
  }

  const slugs = stationSlugs(stations.data);
  const groups = stationsByLine(stations.data, lines.ok ? lines.data : []);
  return (
    <div className="container">
      <h1>{d.mrtIndexTitle}</h1>
      <p className="lead">{format(d.mrtIndexIntro, { km: decimal(config.stationPageDistanceM / 1000) })}</p>
      {groups.map(({ line, stations: members }) => (
        <section key={line?.code ?? 'other'} aria-labelledby={`line-${line?.code ?? 'other'}`}>
          <h2 id={`line-${line?.code ?? 'other'}`}>
            {line && <LineDot colour={line.colour} />} {line ? (localized(line.name, lang) ?? line.code) : d.mrtLines}
          </h2>
          <ul className="station-grid">
            {members.map((s) => {
              const slug = slugFor(slugs, s.stationId);
              const code = line ? s.lines.find((l) => l.lineCode === line.code)?.stationCode : s.lines[0]?.stationCode;
              return slug ? (
                <li key={s.stationId}>
                  {/* No loading ahead: that would be about 190 requests for one look at this page. */}
                  <Link href={`/${lang}/mrt/${slug}`} prefetch={false}>
                    {code && <span className="code">{code}</span>} {localized(s.name, lang)}
                  </Link>
                </li>
              ) : null;
            })}
          </ul>
        </section>
      ))}
    </div>
  );
}
