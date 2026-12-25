import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ChooseCell, ChooseForm } from '@/components/BulkReject';
import { ErrorNotice, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { WantedQueue } from '@/lib/api/types';
import { formatDateTime, wantedSummary } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { bulkText, common, label, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: moderationText.wantedTitle };

export default async function WantedQueuePage() {
  if (!(await can('wanted.moderate'))) {
    return <NoPermission />;
  }

  let queue: WantedQueue;
  try {
    queue = await adminGet<WantedQueue>('/admin/v1/wanted/review');
  } catch (error) {
    return (
      <>
        <PageHeader title={moderationText.wantedTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  return (
    <>
      <PageHeader title={moderationText.wantedTitle} />
      {queue.items.length === 0 ? (
        <p>{common.emptyQueue}</p>
      ) : (
        <ChooseForm kind="wanted" limit={queue.bulkLimit}>
          <TableScroll label={moderationText.wantedTitle}>
            <table>
              <caption className="visually-hidden">{moderationText.wantedTitle}</caption>
              <thead>
                <tr>
                  <th scope="col">{bulkText.chooseColumn}</th>
                  <th scope="col">{moderationText.description}</th>
                  <th scope="col">{moderationText.kind}</th>
                  <th scope="col">{moderationText.reviewReasons}</th>
                  <th scope="col">{common.created}</th>
                </tr>
              </thead>
              <tbody>
                {queue.items.map((item) => {
                  const { title, lang } = wantedSummary(item.ad);
                  return (
                    <tr key={item.ad.id}>
                      <ChooseCell id={item.ad.id} title={title} />
                      <td>
                        <Link href={`/wanted/${item.ad.id}`}><span lang={lang}>{title}</span></Link>
                      </td>
                      <td>{label('wantedKind', item.ad.kind)}</td>
                      <td>{item.reviewReasons.length > 0 ? item.reviewReasons.map((r) => label('reviewReason', r)).join(', ') : common.none}</td>
                      <td>{formatDateTime(item.createdAt)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </TableScroll>
        </ChooseForm>
      )}
    </>
  );
}
