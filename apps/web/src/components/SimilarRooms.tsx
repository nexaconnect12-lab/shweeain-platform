import Link from 'next/link';
import { type Dictionary, format } from '@/i18n/dictionary';
import { searchListings } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { localized } from '@/lib/format';
import type { Lang } from '@/lib/languages';
import { showableItems } from '@/lib/price';
import { toFilter, toQuery } from '@/lib/search-params';
import { similarTo } from '@/lib/similar';
import type { Listing, SearchItem } from '@/lib/types';
import { ListingCard } from './ListingCard';

const SHOWN = 3;

/** Other rooms for somebody who reads an ad, perhaps from a shared link. Nothing when there are none or the search does not answer. */
export async function SimilarRooms({ listing, station, lang, d }: { listing: Listing; station: NonNullable<SearchItem['nearestStation']>; lang: Lang; d: Dictionary }) {
  const search = similarTo(listing, station.stationId);
  // One more than shown: the ad itself is among them.
  const results = await searchListings(toFilter(search, readConfig().country), lang, null, { pageSize: SHOWN + 1, counted: false });
  const items = results.ok ? showableItems(results.data.items).filter((i) => i.listingId !== listing.id).slice(0, SHOWN) : [];
  const name = localized(station.name, lang);
  if (items.length === 0 || !name) {
    return null;
  }

  return (
    <section aria-labelledby="similar">
      <h2 id="similar">{d.similarRoomsTitle}</h2>
      <ol className="results">
        {items.map((item) => (
          <li key={item.listingId}>
            <ListingCard item={item} lang={lang} d={d} />
          </li>
        ))}
      </ol>
      <p>
        <Link href={`/${lang}/search${toQuery(search)}`} prefetch={false} className="button secondary">
          {format(d.similarRoomsMore, { station: name })}
        </Link>
      </p>
    </section>
  );
}
