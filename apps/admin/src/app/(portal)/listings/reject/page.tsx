import type { Metadata } from 'next';
import { RejectSeveral } from '@/components/BulkReject';
import { ErrorNotice, NoPermission, PageHeader } from '@/components/ui';
import type { ListingQueue } from '@/lib/api/types';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { bulkText, common, label } from '@/lib/strings';

export const metadata: Metadata = { title: bulkText.title };

type Props = { searchParams: Promise<{ id?: string | string[] }> };

export default async function RejectListingsPage({ searchParams }: Props) {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('listing.moderate')) {
    return <NoPermission />;
  }

  let queue: ListingQueue;
  try {
    queue = await adminGet<ListingQueue>('/admin/v1/listings/review');
  } catch (error) {
    return (
      <>
        <PageHeader title={bulkText.title} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const waiting = queue.items.map((item) => ({
    id: item.listingId,
    title: item.title.en ?? item.title.my ?? item.listingId,
    lang: item.title.en || !item.title.my ? ('en' as const) : ('my' as const),
    why: item.reviewReasons.map((r) => label('reviewReason', r)).join(', ') || common.none,
  }));
  return <RejectSeveral kind="listings" waiting={waiting} limit={queue.bulkLimit} query={(await searchParams).id} csrf={session.csrfToken} />;
}
