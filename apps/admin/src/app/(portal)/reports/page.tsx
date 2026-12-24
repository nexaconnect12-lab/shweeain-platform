import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { Badge, ErrorNotice, Field, IdLink, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { CasePage } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { CASE_STATUSES, common, label, reportText, SUBJECT_KINDS } from '@/lib/strings';

export const metadata: Metadata = { title: reportText.title };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const one = (value: string | string[] | undefined) => (typeof value === 'string' ? value : undefined);

export default async function ReportsPage({ searchParams }: Props) {
  if (!(await can('reports.view'))) {
    return <NoPermission />;
  }

  const query = await searchParams;
  const status = (CASE_STATUSES as readonly string[]).includes(one(query.status) ?? '') ? (one(query.status) as string) : 'open';
  const kind = (SUBJECT_KINDS as readonly string[]).includes(one(query.kind) ?? '') ? (one(query.kind) as string) : '';
  const cursor = one(query.cursor);
  const params = new URLSearchParams({ status });
  if (kind) {
    params.set('kind', kind);
  }

  const filterQuery = params.toString();
  if (cursor && cursor.length <= 500) {
    params.set('cursor', cursor);
  }

  let page: CasePage | null = null;
  let failure: unknown = null;
  try {
    page = await adminGet<CasePage>(`/admin/v1/reports?${params.toString()}`);
  } catch (error) {
    failure = error;
  }

  return (
    <>
      <PageHeader title={reportText.title} />
      <form method="get" action="/reports" className="filters" aria-label={common.filters}>
        <Field id="status" label={reportText.status}>
          <select id="status" name="status" defaultValue={status}>
            {CASE_STATUSES.map((s) => (
              <option key={s} value={s}>
                {label('caseStatus', s)}
              </option>
            ))}
          </select>
        </Field>
        <Field id="kind" label={reportText.kind}>
          <select id="kind" name="kind" defaultValue={kind}>
            <option value="">{reportText.anyKind}</option>
            {SUBJECT_KINDS.map((k) => (
              <option key={k} value={k}>
                {label('subjectKind', k)}
              </option>
            ))}
          </select>
        </Field>
        <button type="submit">{common.apply}</button>
      </form>
      {failure ? <ErrorNotice error={failure} /> : null}
      {page && page.items.length === 0 ? <p>{reportText.empty}</p> : null}
      {page && page.items.length > 0 ? (
        <TableScroll label={reportText.title}>
          <table>
            <caption className="visually-hidden">{reportText.title}</caption>
            <thead>
              <tr>
                <th scope="col">{reportText.caseTitle}</th>
                <th scope="col">{reportText.kind}</th>
                <th scope="col">{reportText.reportCount}</th>
                <th scope="col">{reportText.opened}</th>
                <th scope="col">{reportText.due}</th>
                <th scope="col">{reportText.reportedUser}</th>
              </tr>
            </thead>
            <tbody>
              {page.items.map((c) => (
                <tr key={c.id}>
                  <td>
                    <Link href={`/reports/${c.id}`} className="mono">
                      {c.id.slice(0, 8)}
                      <span className="visually-hidden"> {c.id}</span>
                    </Link>{' '}
                    {c.urgent ? <Badge tone="urgent">{reportText.urgent}</Badge> : null} {c.overdue ? <Badge tone="overdue">{reportText.overdue}</Badge> : null}
                    {c.status !== 'open' ? <Badge tone="neutral">{label('caseStatus', c.status)}</Badge> : null}
                  </td>
                  <td>{label('subjectKind', c.subjectKind)}</td>
                  <td>{c.reportCount}</td>
                  <td>{formatDateTime(c.openedAt)}</td>
                  <td>{formatDateTime(c.dueAt)}</td>
                  <td>
                    <IdLink href={`/users/${c.reportedUserId}`} id={c.reportedUserId} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
      <nav aria-label={common.pages} className="pager">
        {cursor ? <Link href={`/reports?${filterQuery}`}>{common.first}</Link> : null}
        {page?.nextCursor ? <Link href={`/reports?${filterQuery}&cursor=${encodeURIComponent(page.nextCursor)}`}>{common.next}</Link> : null}
      </nav>
    </>
  );
}
