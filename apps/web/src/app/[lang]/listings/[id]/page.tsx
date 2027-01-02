import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { AmenityFacts } from '@/components/Amenities';
import { Facts } from '@/components/Facts';
import { NearestStation } from '@/components/NearestStation';
import { Photos } from '@/components/Photos';
import { ShareButton } from '@/components/ShareButton';
import { SimilarRooms } from '@/components/SimilarRooms';
import { dictionary, format } from '@/i18n/dictionary';
import { getAmenities, getListing, getResultCard } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { date, decimal, isNow, localized, money } from '@/lib/format';
import * as L from '@/lib/labels';
import { isLang } from '@/lib/languages';
import { showablePrice } from '@/lib/price';
import { alternates, robots, social } from '@/lib/seo';
import { mapOf } from '@/lib/similar';

type Props = { params: Promise<{ lang: string; id: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang, id } = await params;
  if (!isLang(lang)) return {};
  const d = dictionary(lang);
  const config = readConfig();
  const result = await getListing(id);
  if (!result.ok || result.data.countryCode !== config.country || !showablePrice(result.data.price)) {
    return { title: !result.ok && result.error === 'gone' ? d.detailGoneTitle : d.detailNotFoundTitle, robots: robots(config, 'hidden') };
  }

  const l = result.data;
  const title = localized(l.title, lang) ?? d.detailUntitled;
  const description = format(d.metaListingDescription, {
    price: money(l.price.amount, l.price.currency),
    basis: L.basis(d, l.price.basis) ?? d.notStated,
    arrangement: L.arrangement(d, l.arrangement) ?? d.notStated,
    property: L.propertyType(d, l.propertyType) ?? d.notStated,
    available: L.available(d, lang, l.lease.availableFrom),
  });
  const path = `/listings/${l.id}`;
  // A new address when price or cover photo change: social media keep a picture as long as its address stays.
  const version = [l.price.amount, l.price.basis, l.photos?.[0]?.id.slice(-8)].filter(Boolean).join('-');
  return {
    title,
    description,
    alternates: alternates(lang, path),
    robots: robots(config, 'page'),
    ...social(lang, { title, description, path, picture: `${l.id}.jpg?v=${encodeURIComponent(version)}` }),
  };
}

export default async function ListingPage({ params }: Props) {
  const { lang, id } = await params;
  if (!isLang(lang)) notFound();
  const result = await getListing(id);
  if (!result.ok) {
    if (result.error === 'not_found' || result.error === 'gone') {
      // Removed, rented, expired, hidden or never public: 404 with noindex (FR-WEB-03).
      notFound();
    }

    // A server error (5xx) rather than an indexable error page.
    throw new Error(`Listing unavailable: ${result.error}`);
  }

  const config = readConfig();
  if (result.data.countryCode !== config.country) {
    // Another market's listing is not part of this site (the sitemap is per country too).
    notFound();
  }

  if (!showablePrice(result.data.price)) {
    throw new Error('Listing price cannot be shown');
  }

  const d = dictionary(lang);
  const l = result.data;
  const amenityIds = l.amenityIds ?? [];
  // The station comes from search, which may not know a new ad yet: then the page simply does not name one.
  const [amenities, card] = await Promise.all([amenityIds.length > 0 ? getAmenities() : { ok: true as const, data: [] }, getResultCard(l.id)]);
  const station = card.ok ? card.data.nearestStation : null;
  const currency = l.price.currency;
  const title = localized(l.title, lang) ?? d.detailUntitled;
  const description = localized(l.description, lang);
  const ns = d.notStated;
  const stated = (rows: [string, string | null][]) => rows.filter((r): r is [string, string] => r[1] !== null);
  const advertiser = l.advertiser;
  const place = [l.address.building, l.address.street].filter(Boolean).join(', ') || (l.address.town ? localized(l.address.town, lang) : null);
  const posted = l.repostedAt ?? l.publishedAt;
  const about = [
    posted && L.withAge(d, format(d.detailPosted, { date: date(posted, lang) }), posted),
    l.number && format(d.adNumber, { number: l.number }),
    l.views && format(d.detailViews, { count: l.views }),
  ].filter(Boolean);
  return (
    <article className="container listing">
      <h1>{title}</h1>
      {about.length > 0 && <p className="muted">{about.join(' · ')}</p>}
      <Photos photos={l.photos ?? []} d={d} />
      <p className="price large">
        <strong>{format(d.pricePerMonth, { price: money(l.price.amount, currency) })}</strong>
      </p>
      <p className="muted">{format(d.priceBasisLabel, { basis: L.basis(d, l.price.basis) ?? ns })}</p>
      {station && (
        <div className="on-map">
          <NearestStation station={station} lang={lang} d={d} />
          <a href={mapOf(station)} rel="noopener noreferrer">{d.stationOnMap}</a>
        </div>
      )}
      <p>
        <ShareButton url={`${config.siteUrl}/${lang}/listings/${l.id}`} title={title} label={d.detailShare} copied={d.shareCopied} />
      </p>

      <section aria-labelledby="costs">
        <h2 id="costs">{d.detailCosts}</h2>
        <Facts
          notStated={ns}
          rows={[
            [d.factDeposit, L.deposit(d, l.deposit.status, l.deposit.amount, currency, l.deposit.months)],
            [d.factAgentFee, L.agentFee(d, l.agentFee.status, l.agentFee.amount, currency)],
            [d.factUtilities, L.utilities(d, l.utilities.status, l.utilities.amount, currency)],
          ]}
        />
      </section>

      <section aria-labelledby="place">
        <h2 id="place">{d.detailPlace}</h2>
        <Facts
          notStated={ns}
          rows={[
            [d.filterPropertyType, L.propertyType(d, l.propertyType)],
            [d.factFlatType, L.flatType(d, l.flatType)],
            [d.factFloorArea, l.floorAreaSqm === null ? null : format(d.floorAreaValue, { area: decimal(l.floorAreaSqm) })],
            [d.filterArrangement, L.arrangement(d, l.arrangement)],
            ...stated([[d.floorLabel, L.floor(d, l.floorLevel ?? 'unknown')]]),
            [d.factOwnerStaying, L.yesNo(d, l.ownerStaying)],
            [
              d.factOccupancy,
              l.occupancy.current !== null && l.occupancy.max !== null ? format(d.occupancyValue, { current: l.occupancy.current, max: l.occupancy.max }) : null,
            ],
            [d.factSpaces, l.occupancy.available === null ? null : String(l.occupancy.available)],
          ]}
        />
      </section>

      {l.rooms.length > 0 && (
        <section aria-labelledby="rooms">
          <h2 id="rooms">{d.detailRooms}</h2>
          {l.rooms.map((room, i) => (
            <div key={i} className="room">
              <h3>{format(d.detailRoomNumber, { number: i + 1 })}</h3>
              <Facts
                notStated={ns}
                rows={[
                  [d.factRoomType, L.roomType(d, room.roomType)],
                  [d.factBathroom, L.bathroom(d, room.bathroomType)],
                  [d.factBed, L.bed(d, room.bedType)],
                  [d.factFurnishing, L.furnishing(d, room.furnishing)],
                  [d.factMaxOccupancy, room.maxOccupancy === null ? null : String(room.maxOccupancy)],
                ]}
              />
            </div>
          ))}
        </section>
      )}

      <section aria-labelledby="amenities">
        <h2 id="amenities">{d.wizardStepAmenities}</h2>
        <AmenityFacts lang={lang} d={d} groups={amenities} ids={amenityIds} />
      </section>

      <section aria-labelledby="rules">
        <h2 id="rules">{d.detailRules}</h2>
        <Facts
          notStated={ns}
          rows={[
            ...stated([
              [d.forGenderLabel, L.gender(d, l.houseRules.forGender ?? 'unknown')],
              [d.couplesLabel, L.couples(d, l.houseRules.couples ?? 'unknown')],
              [d.airconLabel, L.aircon(d, l.houseRules.aircon ?? 'unknown')],
            ]),
            [d.factCooking, L.cooking(d, l.houseRules.cooking)],
            [d.factSmoking, L.policy(d, l.houseRules.smoking)],
            [d.factVisitors, L.policy(d, l.houseRules.visitors)],
            [d.factPets, L.policy(d, l.houseRules.pets)],
          ]}
        />
      </section>

      <section aria-labelledby="lease">
        <h2 id="lease">{d.factLease}</h2>
        <Facts
          notStated={ns}
          rows={[
            [d.factAvailableFrom, isNow(l.lease.availableFrom) ? d.availableNow : date(l.lease.availableFrom, lang)],
            [d.factLease, L.lease(d, lang, l.lease.minMonths, l.lease.maxMonths) ?? d.leaseTermsNotStated],
            ...(l.availabilityConfirmedAt ? ([[d.factLastConfirmed, date(l.availabilityConfirmedAt, lang)]] as [string, string][]) : []),
          ]}
        />
      </section>

      <section aria-labelledby="about">
        <h2 id="about">{d.detailAbout}</h2>
        {description ? <p className="description">{description}</p> : <p className="muted">{d.detailNoDescription}</p>}
      </section>

      <section aria-labelledby="location">
        <h2 id="location">{d.detailLocation}</h2>
        {place && <p>{place}</p>}
        <p className="muted">{d.detailLocationNote}</p>
      </section>

      {advertiser && (
        <section aria-labelledby="advertiser">
          <h2 id="advertiser">{d.detailAdvertiser}</h2>
          <p>
            {L.advertiserType(d, advertiser.type) ?? d.notStated}
            {advertiser.type === 'agent' && advertiser.ceaNumber && <> · {format(d.ceaNumberDeclared, { number: advertiser.ceaNumber })}</>}
          </p>
          {advertiser.contactVerified && (
            <>
              <p className="tag verified">✓ {d.badgeContactVerified}</p>
              <p className="muted">{d.badgeContactVerifiedNote}</p>
            </>
          )}
        </section>
      )}

      <section aria-labelledby="contact" className="notice">
        <h2 id="contact">{d.detailContact}</h2>
        <p>{d.footerApp}</p>
        {advertiser?.contacts?.includes('whatsapp') && <p>{d.contactWhatsApp}</p>}
      </section>

      {station && <SimilarRooms listing={l} station={station} lang={lang} d={d} />}
    </article>
  );
}
