import type { Metadata } from 'next';
import { ErrorNotice, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { AppErrorList } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, can } from '@/lib/server/session';
import { appErrorText, label } from '@/lib/strings';

export const metadata: Metadata = { title: appErrorText.title };

export default async function AppErrorsPage() {
  if (!(await can('reports.view'))) {
    return <NoPermission />;
  }

  let list: AppErrorList | null = null;
  let failure: unknown = null;
  try {
    list = await adminGet<AppErrorList>('/admin/v1/app-errors');
  } catch (error) {
    failure = error;
  }

  return (
    <>
      <PageHeader title={appErrorText.title}>
        <p>{appErrorText.intro}</p>
      </PageHeader>
      {failure ? <ErrorNotice error={failure} /> : null}
      {list && list.items.length === 0 ? <p>{appErrorText.empty}</p> : null}
      {list && list.items.length > 0 ? (
        <TableScroll label={appErrorText.title}>
          <table>
            <caption className="visually-hidden">{appErrorText.title}</caption>
            <thead>
              <tr>
                <th scope="col">{appErrorText.error}</th>
                <th scope="col">{appErrorText.page}</th>
                <th scope="col">{appErrorText.version}</th>
                <th scope="col">{appErrorText.count}</th>
                <th scope="col">{appErrorText.first}</th>
                <th scope="col">{appErrorText.last}</th>
              </tr>
            </thead>
            <tbody>
              {list.items.map((e) => (
                <tr key={e.id}>
                  <td>
                    {label('appErrorKind', e.kind)}
                    <details>
                      <summary>{appErrorText.details}</summary>
                      <pre>{e.trace}</pre>
                    </details>
                  </td>
                  <td>{e.page}</td>
                  <td>
                    {label('appPlatform', e.platform)} {e.build}
                  </td>
                  <td>{e.count}</td>
                  <td>{formatDateTime(e.firstSeen)}</td>
                  <td>{formatDateTime(e.lastSeen)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
    </>
  );
}
