import Link from 'next/link';
import { type Dictionary, format } from '@/i18n/dictionary';
import { date, localized, money } from '@/lib/format';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import { photoPath } from '@/lib/photos';
import type { SearchItem } from '@/lib/types';
import { LineDot } from './LineDot';

export function ListingCard({ item, lang, d }: { item: SearchItem; lang: Lang; d: Dictionary }) {
  const title = localized(item.title, lang) ?? d.detailUntitled;
  const basis = L.basis(d, item.price.basis);
  const details = [L.arrangement(d, item.arrangement), ...item.roomTypes.map((r) => L.roomType(d, r)), L.propertyType(d, item.propertyType)].filter(
    (v): v is string => v !== null,
  );
  const station = item.nearestStation;
  const cover = photoPath(item.coverPhotoId, 'thumb');
  return (
    <article className={cover ? 'card with-photo' : 'card'}>
      {cover && (
        // The same link as the title, for the mouse only: keyboards and screen readers already have the title.
        // First, so that the text flows around it.
        <Link href={`/${lang}/listings/${item.listingId}`} className="card-photo" tabIndex={-1} aria-hidden="true">
          {/* eslint-disable-next-line @next/next/no-img-element -- see Photos.tsx */}
          <img src={cover} alt="" width={96} height={96} loading="lazy" />
        </Link>
      )}
      <h3 className="card-title">
        <Link href={`/${lang}/listings/${item.listingId}`}>{title}</Link>
      </h3>
      <p className="price">
        <strong>{format(d.pricePerMonth, { price: money(item.price.amount, item.price.currency) })}</strong>
        {basis && <span className="basis"> · {basis}</span>}
      </p>
      {details.length > 0 && <p className="muted">{details.join(' · ')}</p>}
      {station && (
        <p className="station">
          {station.lineColours.map((c, i) => (
            <LineDot key={i} colour={c} />
          ))}{' '}
          {format(d.nearestStation, { station: localized(station.name, lang) ?? station.codes.join(' / ') })} ·{' '}
          {L.distance(d, station.distanceM)}
        </p>
      )}
      <p className="muted">{format(d.listingAvailable, { date: date(item.lease.availableFrom, lang) })}</p>
      <p className="tags">
        {L.advertiserType(d, item.advertiserType) && <span className="tag">{L.advertiserType(d, item.advertiserType)}</span>}
        {item.contactVerified && <span className="tag verified">✓ {d.badgeContactVerified}</span>}
      </p>
    </article>
  );
}
