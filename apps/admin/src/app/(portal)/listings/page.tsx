import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ChooseCell, ChooseForm } from '@/components/BulkReject';
import { ErrorNotice, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { ListingQueue } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { bulkText, common, label, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: moderationText.listingsTitle };

export default async function ListingQueuePage() {
  if (!(await can('listing.moderate'))) {
    return <NoPermission />;
  }

  let queue: ListingQueue;
  try {
    queue = await adminGet<ListingQueue>('/admin/v1/listings/review');
  } catch (error) {
    return (
      <>
        <PageHeader title={moderationText.listingsTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  return (
    <>
      <PageHeader title={moderationText.listingsTitle}>
        <p className="hint">{moderationText.queueLimit}</p>
      </PageHeader>
      {queue.items.length === 0 ? (
        <p>{common.emptyQueue}</p>
      ) : (
        <ChooseForm kind="listings" limit={queue.bulkLimit}>
          <TableScroll label={moderationText.listingsTitle}>
            <table>
              <caption className="visually-hidden">{moderationText.listingsTitle}</caption>
              <thead>
                <tr>
                  <th scope="col">{bulkText.chooseColumn}</th>
                  <th scope="col">{moderationText.title}</th>
                  <th scope="col">{moderationText.reviewReasons}</th>
                  <th scope="col">{common.submitted}</th>
                </tr>
              </thead>
              <tbody>
                {queue.items.map((item) => (
                  <tr key={item.listingId}>
                    <ChooseCell id={item.listingId} title={item.title.en ?? item.title.my ?? item.listingId} />
                    <td>
                      <Link href={`/listings/${item.listingId}`}>{item.title.en ?? <span lang="my">{item.title.my ?? item.listingId}</span>}</Link>
                      {item.title.en && item.title.my ? (
                        <span className="secondary" lang="my">
                          {item.title.my}
                        </span>
                      ) : null}
                    </td>
                    <td>{item.reviewReasons.length > 0 ? item.reviewReasons.map((r) => label('reviewReason', r)).join(', ') : common.none}</td>
                    <td>{formatDateTime(item.submittedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableScroll>
        </ChooseForm>
      )}
    </>
  );
}

