import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { CsrfField, ErrorNotice, Field, IdLink, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { AuditPage } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { auditText, common } from '@/lib/strings';

export const metadata: Metadata = { title: auditText.title };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const TARGET = /^[A-Za-z0-9_.:-]{1,80}$/;
const one = (value: string | string[] | undefined) => (typeof value === 'string' ? value.trim() : '');

/** Links an audit target to its page when the portal has one. */
function targetLink(kind: string, id: string) {
  const page = kind === 'listing' ? 'listings' : kind === 'wanted_request' ? 'wanted' : kind === 'account' ? 'users' : kind === 'case' ? 'reports' : kind === 'feedback' ? 'feedback' : null;
  return page && UUID.test(id) ? <IdLink href={`/${page}/${id}`} id={id} /> : <span className="mono">{id}</span>;
}

export default async function AuditLogPage({ searchParams }: Props) {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('audit.view')) {
    return <NoPermission />;
  }

  const query = await searchParams;
  const actor = one(query.actor);
  const target = one(query.target);
  const before = one(query.before);
  const actorInvalid = actor !== '' && !UUID.test(actor);
  const targetInvalid = target !== '' && !TARGET.test(target);
  const filters = new URLSearchParams();
  if (actor && !actorInvalid) {
    filters.set('actor', actor);
  }

  if (target && !targetInvalid) {
    filters.set('target', target);
  }

  const params = new URLSearchParams(filters);
  if (/^[1-9]\d{0,17}$/.test(before)) {
    params.set('before', before);
  }

  let page: AuditPage | null = null;
  let failure: unknown = null;
  if (!actorInvalid && !targetInvalid) {
    try {
      const qs = params.toString();
      page = await adminGet<AuditPage>(`/admin/v1/audit${qs ? `?${qs}` : ''}`);
    } catch (error) {
      failure = error;
    }
  }

  const filterQs = filters.toString();
  return (
    <>
      <PageHeader title={auditText.title} />
      <form method="post" action="/audit/verify" className="decision">
        <CsrfField token={session.csrfToken} />
        <p className="hint">{auditText.verifyHint}</p>
        <button type="submit">{auditText.verify}</button>
      </form>
      <form method="get" action="/audit" className="filters" aria-label={common.filters}>
        <Field id="actor" label={auditText.actor}>
          <input id="actor" name="actor" type="text" defaultValue={actor} autoComplete="off" spellCheck={false} size={38} aria-invalid={actorInvalid || undefined} aria-describedby={actorInvalid ? 'actor-error' : undefined} />
        </Field>
        <Field id="target" label={auditText.target}>
          <input id="target" name="target" type="text" defaultValue={target} autoComplete="off" spellCheck={false} size={38} aria-invalid={targetInvalid || undefined} aria-describedby={targetInvalid ? 'target-error' : undefined} />
        </Field>
        <button type="submit">{common.apply}</button>
        {filterQs ? <Link href="/audit">{common.clear}</Link> : null}
      </form>
      {actorInvalid ? (
        <p id="actor-error" className="flash flash-error" role="alert">
          {auditText.invalidActor}
        </p>
      ) : null}
      {targetInvalid ? (
        <p id="target-error" className="flash flash-error" role="alert">
          {auditText.invalidTarget}
        </p>
      ) : null}
      {failure ? <ErrorNotice error={failure} /> : null}
      {page && page.items.length === 0 ? <p>{auditText.empty}</p> : null}
      {page && page.items.length > 0 ? (
        <TableScroll label={auditText.title}>
          <table>
            <caption className="visually-hidden">{auditText.title}</caption>
            <thead>
              <tr>
                <th scope="col">{auditText.sequence}</th>
                <th scope="col">{auditText.time}</th>
                <th scope="col">{auditText.actor}</th>
                <th scope="col">{auditText.action}</th>
                <th scope="col">{auditText.targetKind}</th>
                <th scope="col">{auditText.reason}</th>
                <th scope="col">{auditText.details}</th>
                <th scope="col">{auditText.correlation}</th>
                <th scope="col">{auditText.hash}</th>
              </tr>
            </thead>
            <tbody>
              {page.items.map((e) => (
                <tr key={e.sequence}>
                  <td>{e.sequence}</td>
                  <td>{formatDateTime(e.occurredAt)}</td>
                  <td>
                    <IdLink href={`/users/${e.actorId}`} id={e.actorId} />
                    {e.actorRoles.length > 0 ? <span className="secondary">{e.actorRoles.join(', ')}</span> : null}
                  </td>
                  <td>{e.action}</td>
                  <td>
                    {e.targetKind}
                    <br />
                    {targetLink(e.targetKind, e.targetId)}
                  </td>
                  <td>{e.reason ?? common.none}</td>
                  <td>{e.details ?? common.none}</td>
                  <td className="mono">{e.correlationId ?? common.none}</td>
                  <td className="mono" title={e.hash}>
                    {e.hash.slice(0, 12)}…
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
      <nav aria-label={common.pages} className="pager">
        {before ? <Link href={`/audit${filterQs ? `?${filterQs}` : ''}`}>{common.first}</Link> : null}
        {page?.nextBefore ? <Link href={`/audit?${new URLSearchParams([...filters, ['before', String(page.nextBefore)]]).toString()}`}>{auditText.older}</Link> : null}
      </nav>
    </>
  );
}
