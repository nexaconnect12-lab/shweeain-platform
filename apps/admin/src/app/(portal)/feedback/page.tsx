import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ErrorNotice, Field, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { FeedbackPage } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { common, FEEDBACK_STATUSES, feedbackText, label } from '@/lib/strings';

export const metadata: Metadata = { title: feedbackText.title };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const one = (value: string | string[] | undefined) => (typeof value === 'string' ? value : undefined);
const start = (text: string) => (text.length > 120 ? `${[...text].slice(0, 120).join('')}…` : text);

export default async function FeedbackListPage({ searchParams }: Props) {
  if (!(await can('reports.view'))) {
    return <NoPermission />;
  }

  const query = await searchParams;
  const status = (FEEDBACK_STATUSES as readonly string[]).includes(one(query.status) ?? '') ? (one(query.status) as string) : 'new';
  const cursor = one(query.cursor);
  const params = new URLSearchParams({ status });
  if (cursor && cursor.length <= 200) {
    params.set('cursor', cursor);
  }

  let page: FeedbackPage | null = null;
  let failure: unknown = null;
  try {
    page = await adminGet<FeedbackPage>(`/admin/v1/feedback?${params.toString()}`);
  } catch (error) {
    failure = error;
  }

  return (
    <>
      <PageHeader title={feedbackText.title}>
        <p>{feedbackText.intro}</p>
      </PageHeader>
      <form method="get" action="/feedback" className="filters" aria-label={common.filters}>
        <Field id="status" label={feedbackText.status}>
          <select id="status" name="status" defaultValue={status}>
            {FEEDBACK_STATUSES.map((s) => (
              <option key={s} value={s}>
                {label('feedbackStatus', s)}
              </option>
            ))}
          </select>
        </Field>
        <button type="submit">{common.apply}</button>
      </form>
      {failure ? <ErrorNotice error={failure} /> : null}
      {page && page.items.length === 0 ? <p>{feedbackText.empty}</p> : null}
      {page && page.items.length > 0 ? (
        <TableScroll label={feedbackText.title}>
          <table>
            <caption className="visually-hidden">{feedbackText.title}</caption>
            <thead>
              <tr>
                <th scope="col">{feedbackText.message}</th>
                <th scope="col">{feedbackText.topic}</th>
                <th scope="col">{feedbackText.screenshot}</th>
                <th scope="col">{feedbackText.received}</th>
              </tr>
            </thead>
            <tbody>
              {page.items.map((f) => (
                <tr key={f.id}>
                  <td>
                    <Link href={`/feedback/${f.id}`}>{start(f.text)}</Link>
                  </td>
                  <td>{label('feedbackTopic', f.topic)}</td>
                  <td>{f.hasScreenshot ? feedbackText.yes : common.none}</td>
                  <td>{formatDateTime(f.createdAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
      <nav aria-label={common.pages} className="pager">
        {cursor ? <Link href={`/feedback?status=${status}`}>{common.first}</Link> : null}
        {page?.nextCursor ? <Link href={`/feedback?status=${status}&cursor=${encodeURIComponent(page.nextCursor)}`}>{common.next}</Link> : null}
      </nav>
    </>
  );
}
