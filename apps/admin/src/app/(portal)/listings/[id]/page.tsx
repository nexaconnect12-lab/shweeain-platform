import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { AppLink as Link } from '@/components/AppLink';
import { ModerationForms } from '@/components/ModerationForms';
import { ErrorNotice, Facts, IdLink, LocalTextView, NoPermission, PageHeader, StateLabel, TableScroll } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { ListingModeration, PublicListing } from '@/lib/api/types';
import { formatDate, formatDateTime, money, orUnknown } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, label, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: moderationText.listingTitle };

type Props = { params: Promise<{ id: string }> };

function terms(t: { status: string; amount: number | null }, currency: string): string {
  return t.amount === null ? label('terms', t.status) : `${label('terms', t.status)} (${money(t.amount, currency)})`;
}

function listingFacts(l: PublicListing): [string, string][] {
  const currency = l.price.currency;
  return [
    [moderationText.price, `${money(l.price.amount, currency)} · ${label('basis', l.price.basis)} · ${label('period', l.price.period)}`],
    [moderationText.propertyType, `${label('propertyType', l.propertyType)} · ${label('flatType', l.flatType)}`],
    [moderationText.floorArea, l.floorAreaSqm === null ? common.unknown : moderationText.floorAreaText(l.floorAreaSqm)],
    [moderationText.floorLevel, label('floorLevel', l.floorLevel ?? 'unknown')],
    [moderationText.arrangement, label('arrangement', l.arrangement)],
    [moderationText.ownerStaying, label('answer', l.ownerStaying)],
    [moderationText.deposit, l.deposit.months !== null ? moderationText.depositMonths(label('terms', l.deposit.status), l.deposit.months) : terms(l.deposit, currency)],
    [moderationText.agentFee, terms(l.agentFee, currency)],
    [moderationText.utilities, terms(l.utilities, currency)],
    [moderationText.occupancy, moderationText.occupancyText(orUnknown(l.occupancy.max), orUnknown(l.occupancy.current), orUnknown(l.occupancy.available))],
    [moderationText.availableFrom, formatDate(l.lease.availableFrom)],
    [moderationText.lease, moderationText.leaseText(orUnknown(l.lease.minMonths), orUnknown(l.lease.maxMonths))],
    [moderationText.forGender, label('gender', l.houseRules.forGender ?? 'unknown')],
    [moderationText.couples, label('couples', l.houseRules.couples ?? 'unknown')],
    [moderationText.aircon, label('aircon', l.houseRules.aircon ?? 'unknown')],
    [
      moderationText.houseRules,
      moderationText.houseRulesText(label('policy', l.houseRules.cooking), label('policy', l.houseRules.smoking), label('policy', l.houseRules.visitors), label('policy', l.houseRules.pets)),
    ],
    [moderationText.address, [l.address.street, l.address.building].filter(Boolean).join(', ')],
    [moderationText.contactChannels, l.contactChannels.length > 0 ? l.contactChannels.map((c) => label('channel', c)).join(', ') : common.none],
    [moderationText.advertiserType, l.advertiser ? label('advertiserType', l.advertiser.type) : common.unknown],
    [moderationText.ceaNumber, l.advertiser?.ceaNumber ?? common.none],
    [moderationText.contactVerified, l.advertiser ? (l.advertiser.contactVerified ? common.yes : common.no) : common.unknown],
    [moderationText.photos, String(l.photos.length)],
    [moderationText.published, formatDateTime(l.publishedAt)],
    [moderationText.expires, formatDateTime(l.expiresAt)],
  ];
}

/** States in which Core.Api lets a moderator read an ad's photos. */
const PHOTO_STATES = ['pending_review', 'active'];

/** Shown above the decision: a moderator must see the photos before publishing them. */
function Photos({ listingId, photos, state }: { listingId: string; photos: { id: string }[]; state: string }) {
  return (
    <section aria-labelledby="photos-heading" className="panel">
      <h2 id="photos-heading">{moderationText.photosHeading(photos.length)}</h2>
      {PHOTO_STATES.includes(state) ? (
        <>
          <p>{moderationText.photosHint}</p>
          <ul className="photos">
            {photos.map((p, i) => (
              <li key={p.id}>
                <a href={`/photos/${encodeURIComponent(p.id)}/large`} target="_blank" rel="noopener noreferrer" aria-label={moderationText.photoLink(i + 1, photos.length)}>
                  {/* Not next/image: its optimiser would fetch without the session and cache photos that are not public. */}
                  {/* eslint-disable-next-line @next/next/no-img-element */}
                  <img src={`/photos/${encodeURIComponent(p.id)}/medium`} alt={moderationText.photoAlt(i + 1, photos.length)} />
                </a>
                <Link href={`/listings/${listingId}/photos/${p.id}`} aria-label={moderationText.photoRemoveNumber(i + 1, photos.length)}>
                  {moderationText.photoRemove}
                </Link>
              </li>
            ))}
          </ul>
        </>
      ) : (
        <p>{moderationText.photosUnavailable}</p>
      )}
    </section>
  );
}

export default async function ListingDetailPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('reports.view') && !me.permissions.includes('listing.moderate')) {
    return <NoPermission />;
  }

  let view: ListingModeration;
  try {
    view = await adminGet<ListingModeration>(`/admin/v1/listings/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={moderationText.listingTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const l = view.listing;
  return (
    <>
      <PageHeader title={`${moderationText.listingTitle}: ${l.title.en ?? l.title.my ?? id}`}>
        <Facts
          items={[
            [common.id, <span className="mono" key="id">{id}</span>],
            [moderationText.number, l.number ?? common.none],
            [common.state, <StateLabel key="state" state={view.state} />],
            [moderationText.reviewReasons, view.reviewReasons.length > 0 ? view.reviewReasons.map((r) => label('reviewReason', r)).join(', ') : common.none],
            [moderationText.advertiser, me.permissions.includes('users.view') ? <IdLink key="adv" href={`/users/${view.advertiserId}`} id={view.advertiserId} /> : <span className="mono">{view.advertiserId}</span>],
          ]}
        />
      </PageHeader>
      {me.permissions.includes('listing.moderate') && l.photos.length > 0 ? <Photos listingId={id} photos={l.photos} state={view.state} /> : null}
      {me.permissions.includes('listing.moderate') ? <ModerationForms kind="listings" id={id} state={view.state} csrf={session.csrfToken} /> : null}
      <section aria-labelledby="public-heading" className="panel">
        <h2 id="public-heading">{moderationText.publicView}</h2>
        <h3>{moderationText.title}</h3>
        <LocalTextView text={l.title} />
        <h3>{moderationText.description}</h3>
        <LocalTextView text={l.description} />
        <Facts items={listingFacts(l)} />
        {l.rooms.length > 0 ? (
          <TableScroll label={moderationText.rooms}>
            <table>
              <caption>{moderationText.rooms}</caption>
              <thead>
                <tr>
                  <th scope="col">{moderationText.roomCol}</th>
                  <th scope="col">{moderationText.bathroomCol}</th>
                  <th scope="col">{moderationText.bedCol}</th>
                  <th scope="col">{moderationText.furnishingCol}</th>
                  <th scope="col">{moderationText.maxOccupancyCol}</th>
                </tr>
              </thead>
              <tbody>
                {l.rooms.map((r, i) => (
                  <tr key={i}>
                    <td>{label('roomType', r.roomType)}</td>
                    <td>{label('bathroomType', r.bathroomType)}</td>
                    <td>{label('bedType', r.bedType)}</td>
                    <td>{label('furnishing', r.furnishing)}</td>
                    <td>{orUnknown(r.maxOccupancy)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableScroll>
        ) : null}
      </section>
    </>
  );
}
