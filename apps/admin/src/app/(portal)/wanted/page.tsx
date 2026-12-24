import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ErrorNotice, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { WantedQueue } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { common, label, moderationText } from '@/lib/strings';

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
        <TableScroll label={moderationText.wantedTitle}>
          <table>
            <caption className="visually-hidden">{moderationText.wantedTitle}</caption>
            <thead>
              <tr>
                <th scope="col">{moderationText.description}</th>
                <th scope="col">{moderationText.kind}</th>
                <th scope="col">{moderationText.reviewReasons}</th>
                <th scope="col">{common.created}</th>
              </tr>
            </thead>
            <tbody>
              {queue.items.map((item) => {
                const text = item.ad.description.en ?? item.ad.description.my;
                const summary = text ? (text.length > 80 ? `${text.slice(0, 80)}…` : text) : item.ad.id;
                return (
                  <tr key={item.ad.id}>
                    <td>
                      <Link href={`/wanted/${item.ad.id}`}>{item.ad.description.en ? summary : <span lang="my">{summary}</span>}</Link>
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
      )}
    </>
  );
}
