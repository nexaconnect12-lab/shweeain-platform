import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { notFound } from 'next/navigation';
import { Badge, CsrfField, ErrorNotice, Facts, Field, IdLink, NoPermission, NoteField, PageHeader, StateLabel, TableScroll } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { AdminUser } from '@/lib/api/types';
import { keptField } from '@/lib/kept';
import { formatDateTime, orUnknown } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { appealText, common, label, reportText, userText } from '@/lib/strings';

export const metadata: Metadata = { title: userText.title };

type Props = { params: Promise<{ id: string }> };

function Counts({ caption, counts }: { caption: string; counts: Record<string, number> }) {
  const entries = Object.entries(counts);
  return (
    <section className="panel">
      <h2>{caption}</h2>
      {entries.length === 0 ? (
        <p>{common.none}</p>
      ) : (
        <TableScroll label={caption}>
          <table>
            <caption className="visually-hidden">{caption}</caption>
            <thead>
              <tr>
                <th scope="col">{userText.countState}</th>
                <th scope="col">{userText.count}</th>
              </tr>
            </thead>
            <tbody>
              {entries.map(([state, count]) => (
                <tr key={state}>
                  <td>
                    <StateLabel state={state} />
                  </td>
                  <td>{count}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      )}
    </section>
  );
}

export default async function UserPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('users.view')) {
    return <NoPermission />;
  }

  let user: AdminUser;
  try {
    user = await adminGet<AdminUser>(`/admin/v1/users/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={userText.title} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const canSuspend = me.permissions.includes('users.suspend') && user.userId !== me.userId;
  // The suspension record decides: the profile flag is set first, so a partly applied suspension still shows "apply again".
  const active = user.suspensions.find((s) => s.active) ?? null;
  const suspended = active !== null || user.suspendedAt !== null;
  const canRecord =
    active !== null &&
    me.permissions.includes('reports.handle') &&
    user.userId !== me.userId &&
    !user.appeals.some((a) => a.subjectKind === 'suspension' && Date.parse(a.decisionAt) === Date.parse(active.suspendedAt));
  const unsuspend = canSuspend && suspended ? await takeKept(`/users/${user.userId}/actions`, 'unsuspend') : null;
  const appeal = canRecord ? await takeKept(`/users/${user.userId}/actions`, 'appeal') : null;
  return (
    <>
      <PageHeader title={`${userText.title}: ${user.displayName ?? user.userId}`}>
        <p>
          {suspended ? <Badge tone="urgent">{userText.suspendedSince} {formatDateTime(user.suspendedAt)}</Badge> : null}
          {user.deleted ? <Badge tone="neutral">{userText.deleted}</Badge> : null}
        </p>
      </PageHeader>
      <section className="panel" aria-labelledby="profile-heading">
        <h2 id="profile-heading">{userText.profile}</h2>
        {!user.hasProfile ? <p>{userText.noProfile}</p> : null}
        <Facts
          items={[
            [common.id, <span className="mono" key="id">{user.userId}</span>],
            [userText.displayName, orUnknown(user.displayName)],
            [userText.language, orUnknown(user.language)],
            [common.created, formatDateTime(user.createdAt)],
            ...(user.hasProfile ? ([[userText.deleted, user.deleted ? common.yes : common.no]] as [string, React.ReactNode][]) : []),
            [userText.deletionScheduled, user.deletionScheduledFor ? formatDateTime(user.deletionScheduledFor) : common.none],
            [userText.advertiserKind, user.advertiserKind ? label('advertiserType', user.advertiserKind) : common.none],
            // Unknown without a profile: not shown rather than shown as "No" or 0.
            ...(user.hasProfile
              ? ([
                  [userText.hasCea, user.hasCeaNumber ? common.yes : common.no],
                  [userText.blockCount, String(user.blockCount)],
                ] as [string, React.ReactNode][])
              : []),
          ]}
        />
      </section>

      {canSuspend && !user.deleted && !suspended ? (
        <p>
          <Link href={`/users/${user.userId}/suspend`} className="button-link button-danger">
            {userText.suspend}
          </Link>
        </p>
      ) : null}
      {canSuspend && suspended ? (
        <section className="panel" aria-labelledby="unsuspend-heading">
          <h2 id="unsuspend-heading">{userText.unsuspend}</h2>
          <form method="post" action={`/users/${user.userId}/actions`} className="decision">
            <p className="hint">{userText.unsuspendHint}</p>
            <CsrfField token={session.csrfToken} />
            <input type="hidden" name="action" value="unsuspend" />
            <NoteField id="unsuspend-note" kept={unsuspend} />
            <button type="submit">{userText.unsuspend}</button>
          </form>
          {active ? (
            <form method="post" action={`/users/${user.userId}/actions`} className="decision">
              <p className="hint">{userText.reapplyHint}</p>
              <CsrfField token={session.csrfToken} />
              <input type="hidden" name="action" value="suspend" />
              <input type="hidden" name="reason" value={active.reason} />
              <input type="hidden" name="confirm" value="yes" />
              <button type="submit" className="button-danger">{userText.reapply}</button>
            </form>
          ) : null}
        </section>
      ) : null}

      {canRecord ? (
        <section className="panel" aria-labelledby="record-appeal-heading">
          <h2 id="record-appeal-heading">{appealText.record}</h2>
          <form method="post" action={`/users/${user.userId}/actions`} className="decision">
            <p className="hint">{appealText.recordHint}</p>
            <CsrfField token={session.csrfToken} />
            <input type="hidden" name="action" value="appeal" />
            <Field id="appeal-date" label={appealText.receivedOn} hint={appealText.receivedOnHint} required>
              <input id="appeal-date" name="receivedOn" type="date" required aria-describedby="appeal-date-hint" defaultValue={keptField(appeal, 'receivedOn').value} />
            </Field>
            <Field id="appeal-text" label={appealText.recordText} hint={appealText.recordTextHint} required>
              <textarea id="appeal-text" name="explanation" rows={5} maxLength={1000} required aria-describedby="appeal-text-hint" defaultValue={keptField(appeal, 'explanation').value} />
            </Field>
            <button type="submit">{appealText.recordButton}</button>
          </form>
        </section>
      ) : null}

      {active !== null && !user.deleted && user.userId !== me.userId && me.permissions.includes('reports.handle') ? (
        <section className="panel" aria-labelledby="data-link-heading">
          <h2 id="data-link-heading">{userText.dataLink}</h2>
          <form method="post" action={`/users/${user.userId}/actions`} className="decision">
            <p className="hint">{userText.dataLinkHint}</p>
            <CsrfField token={session.csrfToken} />
            <input type="hidden" name="action" value="data-link" />
            <button type="submit">{userText.dataLinkButton}</button>
          </form>
        </section>
      ) : null}

      <div className="columns">
        <Counts caption={userText.listings} counts={user.listings} />
        <Counts caption={userText.wanted} counts={user.wantedRequests} />
      </div>

      <section className="panel" aria-labelledby="suspensions-heading">
        <h2 id="suspensions-heading">{userText.suspensions}</h2>
        {user.suspensions.length === 0 ? (
          <p>{common.none}</p>
        ) : (
          <TableScroll label={userText.suspensions}>
            <table>
              <caption className="visually-hidden">{userText.suspensions}</caption>
              <thead>
                <tr>
                  <th scope="col">{common.reason}</th>
                  <th scope="col">{userText.suspendedSince}</th>
                  <th scope="col">{userText.suspendedBy}</th>
                  <th scope="col">{common.note}</th>
                  <th scope="col">{userText.lifted}</th>
                  <th scope="col">{userText.liftNote}</th>
                </tr>
              </thead>
              <tbody>
                {user.suspensions.map((s) => (
                  <tr key={s.id}>
                    <td>
                      {label('suspensionReason', s.reason)} {s.active ? <Badge tone="urgent">{userText.active}</Badge> : null}
                    </td>
                    <td>{formatDateTime(s.suspendedAt)}</td>
                    <td>
                      <IdLink href={`/users/${s.suspendedBy}`} id={s.suspendedBy} />
                    </td>
                    <td>{s.note ?? common.none}</td>
                    <td>{s.liftedAt ? formatDateTime(s.liftedAt) : common.no}</td>
                    <td>{s.liftNote ?? common.none}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableScroll>
        )}
      </section>

      <section className="panel" aria-labelledby="appeals-heading">
        <h2 id="appeals-heading">{userText.appeals}</h2>
        {user.appeals.length === 0 ? (
          <p>{common.none}</p>
        ) : (
          <TableScroll label={userText.appeals}>
            <table>
              <caption className="visually-hidden">{userText.appeals}</caption>
              <thead>
                <tr>
                  <th scope="col">{appealText.appeal}</th>
                  <th scope="col">{appealText.about}</th>
                  <th scope="col">{appealText.status}</th>
                  <th scope="col">{appealText.received}</th>
                </tr>
              </thead>
              <tbody>
                {user.appeals.map((a) => (
                  <tr key={a.id}>
                    <td>
                      <IdLink href={`/appeals/${a.id}`} id={a.id} />
                    </td>
                    <td>{label('appealSubject', a.subjectKind)}</td>
                    <td>{label('appealStatus', a.status)}</td>
                    <td>{formatDateTime(a.createdAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableScroll>
        )}
      </section>

      <section className="panel" aria-labelledby="cases-heading">
        <h2 id="cases-heading">{userText.cases}</h2>
        {user.cases.length === 0 ? (
          <p>{common.none}</p>
        ) : (
          <TableScroll label={userText.cases}>
            <table>
              <caption className="visually-hidden">{userText.cases}</caption>
              <thead>
                <tr>
                  <th scope="col">{reportText.caseTitle}</th>
                  <th scope="col">{reportText.kind}</th>
                  <th scope="col">{reportText.status}</th>
                  <th scope="col">{reportText.opened}</th>
                </tr>
              </thead>
              <tbody>
                {user.cases.map((c) => (
                  <tr key={c.id}>
                    <td>
                      <IdLink href={`/reports/${c.id}`} id={c.id} />
                    </td>
                    <td>{label('subjectKind', c.subjectKind)}</td>
                    <td>{label('caseStatus', c.status)}</td>
                    <td>{formatDateTime(c.openedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableScroll>
        )}
      </section>
    </>
  );
}
