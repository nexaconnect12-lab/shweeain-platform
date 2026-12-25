import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { Badge, ErrorNotice, Field, IdLink, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { AppealPage } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { APPEAL_STATUSES, appealText, common, label } from '@/lib/strings';

export const metadata: Metadata = { title: appealText.title };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const one = (value: string | string[] | undefined) => (typeof value === 'string' ? value : undefined);

export default async function AppealsPage({ searchParams }: Props) {
  if (!(await can('reports.view'))) {
    return <NoPermission />;
  }

  const query = await searchParams;
  const status = (APPEAL_STATUSES as readonly string[]).includes(one(query.status) ?? '') ? (one(query.status) as string) : 'open';
  const cursor = one(query.cursor);
  const params = new URLSearchParams({ status });
  if (cursor && cursor.length <= 200) {
    params.set('cursor', cursor);
  }

  let page: AppealPage | null = null;
  let failure: unknown = null;
  try {
    page = await adminGet<AppealPage>(`/admin/v1/appeals?${params.toString()}`);
  } catch (error) {
    failure = error;
  }

  return (
    <>
      <PageHeader title={appealText.title}>
        <p>{appealText.intro}</p>
      </PageHeader>
      <form method="get" action="/appeals" className="filters" aria-label={common.filters}>
        <Field id="status" label={appealText.status}>
          <select id="status" name="status" defaultValue={status}>
            {APPEAL_STATUSES.map((s) => (
              <option key={s} value={s}>
                {label('appealStatus', s)}
              </option>
            ))}
          </select>
        </Field>
        <button type="submit">{common.apply}</button>
      </form>
      {failure ? <ErrorNotice error={failure} /> : null}
      {page && page.items.length === 0 ? <p>{appealText.empty}</p> : null}
      {page && page.items.length > 0 ? (
        <TableScroll label={appealText.title}>
          <table>
            <caption className="visually-hidden">{appealText.title}</caption>
            <thead>
              <tr>
                <th scope="col">{appealText.appeal}</th>
                <th scope="col">{appealText.about}</th>
                <th scope="col">{appealText.decisionReason}</th>
                <th scope="col">{appealText.received}</th>
                <th scope="col">{status === 'open' ? appealText.due : appealText.decided}</th>
                <th scope="col">{appealText.member}</th>
              </tr>
            </thead>
            <tbody>
              {page.items.map((a) => (
                <tr key={a.id}>
                  <td>
                    <Link href={`/appeals/${a.id}`} className="mono">
                      {a.id.slice(0, 8)}
                      <span className="visually-hidden"> {a.id}</span>
                    </Link>{' '}
                    {a.overdue ? <Badge tone="overdue">{appealText.overdue}</Badge> : null}
                  </td>
                  <td>{label('appealSubject', a.subjectKind)}</td>
                  <td>{label(a.subjectKind === 'suspension' ? 'suspensionReason' : 'moderationReason', a.decisionReason)}</td>
                  <td>{formatDateTime(a.createdAt)}</td>
                  <td>{formatDateTime(status === 'open' ? a.dueAt : a.closedAt)}</td>
                  <td>
                    <IdLink href={`/users/${a.userId}`} id={a.userId} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
      <nav aria-label={common.pages} className="pager">
        {cursor ? <Link href={`/appeals?status=${status}`}>{common.first}</Link> : null}
        {page?.nextCursor ? <Link href={`/appeals?status=${status}&cursor=${encodeURIComponent(page.nextCursor)}`}>{common.next}</Link> : null}
      </nav>
    </>
  );
}
