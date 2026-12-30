import Link from 'next/link';
import { dictionary, format } from '@/i18n/dictionary';
import { getAreas, searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { localized } from '@/lib/format';
import type { Lang } from '@/lib/languages';
import { showableItems } from '@/lib/price';
import { parseSearch, toFilter, toQuery } from '@/lib/search-params';
import { ResultList } from './Results';

const OTHERS = 6;

/** The page of a room that was rented or whose ad ended: nothing of the old ad, and other rooms in the same area. */
export async function EndedListing({ lang, areaId }: { lang: Lang; areaId: number | undefined }) {
  const d = dictionary(lang);
  const search = parseSearch(areaId === undefined ? {} : { area: String(areaId) });
  const [areas, results] =
    areaId === undefined ? [null, null] : await Promise.all([getAreas(), searchListings(toFilter(search, readConfig().country), lang, null, { pageSize: OTHERS, counted: false })]);
  const area = areas?.ok ? localized(areas.data.find((a) => a.areaId === areaId)?.name, lang) : null;
  const items = area && results?.ok ? showableItems(results.data.items) : [];
  return (
    <div className="container">
      <h1>{d.detailGoneTitle}</h1>
      <p>{d.endedMessage}</p>
      {area && items.length > 0 ? (
        <>
          <h2>{format(d.endedOthers, { area })}</h2>
          <ResultList items={items} lang={lang} d={d} />
          <p>
            <Link href={`/${lang}/search${toQuery(search)}`} className="button">
              {format(d.endedSeeAll, { area })}
            </Link>
          </p>
        </>
      ) : (
        <p>
          <Link href={`/${lang}/search`}>{d.searchAgain}</Link>
        </p>
      )}
    </div>
  );
}
