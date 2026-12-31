import Link from 'next/link';
import { type Dictionary, format } from '@/i18n/dictionary';
import { date, localized, money } from '@/lib/format';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import { cardPhotos } from '@/lib/photos';
import type { SearchItem } from '@/lib/types';
import { LineDot } from './LineDot';
import { NoPhoto } from './NoPhoto';
import { CardPhotos } from './PhotoStrip';

/** `near`: the searched postal code, for the distance from it. */
export function ListingCard({ item, lang, d, near }: { item: SearchItem; lang: Lang; d: Dictionary; near?: string | null }) {
  const title = localized(item.title, lang) ?? d.detailUntitled;
  const basis = L.basis(d, item.price.basis);
  const details = [L.arrangement(d, item.arrangement), ...item.roomTypes.map((r) => L.roomType(d, r)), L.propertyType(d, item.propertyType)].filter(
    (v): v is string => v !== null,
  );
  const station = item.nearestStation;
  const photos = cardPhotos(item);
  const gender = L.genderOnly(d, item.houseRules?.forGender ?? 'unknown');
  return (
    <article className="card">
      {photos.length > 0 ? <CardPhotos href={`/${lang}/listings/${item.listingId}`} photos={photos} /> : <NoPhoto d={d} />}
      <h3 className="card-title">
        <Link href={`/${lang}/listings/${item.listingId}`} prefetch={false}>{title}</Link>
      </h3>
      <p className="price">
        <strong>{format(d.pricePerMonth, { price: money(item.price.amount, item.price.currency) })}</strong>
        {basis && <span className="basis"> · {basis}</span>}
      </p>
      {details.length > 0 && <p className="muted">{details.join(' · ')}</p>}
      {near && typeof item.distanceFromPointM === 'number' && <p className="station">{L.fromPostalCode(d, item.distanceFromPointM, near)}</p>}
      {station && (
        <p className="station">
          {station.lineColours.map((c, i) => (
            <LineDot key={i} colour={c} />
          ))}{' '}
          {format(d.nearestStation, { station: localized(station.name, lang) ?? station.codes.join(' / ') })} ·{' '}
          {L.distance(d, station.distanceM)}
        </p>
      )}
      <p className="muted">{L.available(d, lang, item.lease.availableFrom)}</p>
      {item.listedAt && <p className="muted">{L.withAge(d, format(d.cardListedOn, { date: date(item.listedAt, lang) }), item.listedAt)}</p>}
      <p className="tags">
        {gender && <span className="tag">{gender}</span>}
        {L.advertiserType(d, item.advertiserType) && <span className="tag">{L.advertiserType(d, item.advertiserType)}</span>}
        {item.contactVerified && <span className="tag verified">✓ {d.badgeContactVerified}</span>}
      </p>
    </article>
  );
}
