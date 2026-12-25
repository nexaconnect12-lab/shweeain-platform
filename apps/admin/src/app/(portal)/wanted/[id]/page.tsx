import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { notFound } from 'next/navigation';
import { ModerationForms } from '@/components/ModerationForms';
import { ErrorNotice, Facts, IdLink, LocalTextView, NoPermission, PageHeader, StateLabel } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { AmenityList, WantedCriteria, WantedModeration } from '@/lib/api/types';
import { formatDate, formatDateTime, money, orUnknown } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, label, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: moderationText.wantedAdTitle };

type Props = { params: Promise<{ id: string }> };

const list = (group: string, codes: string[]) => (codes.length > 0 ? codes.map((c) => label(group, c)).join(', ') : common.none);

/** The names of the amenities on the ad; their numbers when the list cannot be read. */
async function amenityNames(ids: number[]): Promise<string> {
  if (ids.length === 0) {
    return common.none;
  }

  let names = new Map<number, string>();
  try {
    const { groups } = await adminGet<AmenityList>('/listings/v1/amenities');
    names = new Map(groups.flatMap((g) => g.amenities.map((a) => [a.id, a.name.en] as const)));
  } catch (error) {
    if (!isApiError(error)) {
      throw error;
    }
  }

  return ids.map((id) => names.get(id) ?? `#${id}`).join(', ');
}

function criteriaFacts(c: WantedCriteria, amenities: string): [string, string][] {
  return [
    [moderationText.budget, `${money(c.budget.max, c.budget.currency)} · ${label('basis', c.budget.basis)}`],
    [moderationText.stations, c.stations.length > 0 ? c.stations.map((s) => s.name.en ?? String(s.id)).join(', ') : common.none],
    [moderationText.areas, c.areas.length > 0 ? c.areas.map((a) => a.name.en).join(', ') : common.none],
    [moderationText.moveIn, formatDate(c.moveIn)],
    [moderationText.groupSize, String(c.groupSize)],
    [moderationText.roomTypes, list('roomType', c.roomTypes)],
    [moderationText.arrangement, list('arrangement', c.arrangements)],
    [moderationText.propertyType, list('propertyType', c.propertyTypes)],
    [moderationText.lease, orUnknown(c.leaseMonths)],
    [moderationText.preferredAmenities, amenities],
  ];
}

export default async function WantedDetailPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('reports.view') && !me.permissions.includes('wanted.moderate')) {
    return <NoPermission />;
  }

  let view: WantedModeration;
  try {
    view = await adminGet<WantedModeration>(`/admin/v1/wanted/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={moderationText.wantedAdTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const r = view.request;
  const amenities = await amenityNames(r.ad.criteria?.preferredAmenityIds ?? []);
  return (
    <>
      <PageHeader title={moderationText.wantedAdTitle}>
        <Facts
          items={[
            [common.id, <span className="mono" key="id">{id}</span>],
            [common.state, <StateLabel key="state" state={r.state} />],
            [moderationText.kind, label('wantedKind', r.ad.kind)],
            [moderationText.reviewReasons, r.reviewReasons.length > 0 ? r.reviewReasons.map((x) => label('reviewReason', x)).join(', ') : common.none],
            [moderationText.owner, me.permissions.includes('users.view') ? <IdLink key="owner" href={`/users/${view.ownerId}`} id={view.ownerId} /> : <span className="mono">{view.ownerId}</span>],
            [common.created, formatDateTime(r.createdAt)],
            [common.updated, formatDateTime(r.updatedAt)],
          ]}
        />
      </PageHeader>
      {me.permissions.includes('wanted.moderate') ? <ModerationForms kind="wanted" id={id} state={r.state} csrf={session.csrfToken} /> : null}
      <section aria-labelledby="public-heading" className="panel">
        <h2 id="public-heading">{moderationText.publicView}</h2>
        <h3>{moderationText.description}</h3>
        <LocalTextView text={r.ad.description} />
        {r.ad.criteria ? <Facts items={criteriaFacts(r.ad.criteria, amenities)} /> : null}
        <Facts
          items={[
            [moderationText.aboutMe, list('lifestyle', r.ad.lifestyle.aboutMe)],
            [moderationText.lookingFor, list('lifestyle', r.ad.lifestyle.lookingFor)],
            [moderationText.contactChannels, list('channel', r.ad.contactChannels)],
            [moderationText.linkedListing, r.ad.linkedListingId ? <Link key="linked" href={`/listings/${r.ad.linkedListingId}`}>{r.ad.linkedListingId}</Link> : common.none],
          ]}
        />
      </section>
    </>
  );
}
