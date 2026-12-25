import type { Metadata } from 'next';
import { RejectSeveral } from '@/components/BulkReject';
import { ErrorNotice, NoPermission, PageHeader } from '@/components/ui';
import type { WantedQueue } from '@/lib/api/types';
import { wantedSummary } from '@/lib/format';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { bulkText, common, label } from '@/lib/strings';

export const metadata: Metadata = { title: bulkText.title };

type Props = { searchParams: Promise<{ id?: string | string[] }> };

export default async function RejectWantedPage({ searchParams }: Props) {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('wanted.moderate')) {
    return <NoPermission />;
  }

  let queue: WantedQueue;
  try {
    queue = await adminGet<WantedQueue>('/admin/v1/wanted/review');
  } catch (error) {
    return (
      <>
        <PageHeader title={bulkText.title} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const waiting = queue.items.map((item) => ({
    id: item.ad.id,
    ...wantedSummary(item.ad),
    why: item.reviewReasons.map((r) => label('reviewReason', r)).join(', ') || common.none,
  }));
  return <RejectSeveral kind="wanted" waiting={waiting} limit={queue.bulkLimit} query={(await searchParams).id} csrf={session.csrfToken} />;
}
