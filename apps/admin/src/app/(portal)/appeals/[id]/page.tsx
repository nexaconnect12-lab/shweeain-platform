import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { Badge, CsrfField, ErrorNotice, Facts, IdLink, NoPermission, NoteField, PageHeader } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { AppealDetail } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { appealText, common, label } from '@/lib/strings';

export const metadata: Metadata = { title: appealText.appeal };

type Props = { params: Promise<{ id: string }> };

const subjectPages: Record<string, string> = { listing: 'listings', wanted_request: 'wanted', suspension: 'users' };

export default async function AppealPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('reports.view')) {
    return <NoPermission />;
  }

  let detail: AppealDetail;
  try {
    detail = await adminGet<AppealDetail>(`/admin/v1/appeals/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={appealText.appeal} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const a = detail.appeal;
  const suspension = a.subjectKind === 'suspension';
  const page = subjectPages[a.subjectKind];
  const deciding = a.status === 'open' && !detail.blocked;
  const accept = deciding ? await takeKept(`/appeals/${a.id}/decide`, 'accept') : null;
  const decline = deciding ? await takeKept(`/appeals/${a.id}/decide`, 'decline') : null;
  const account = (userId: string) => <IdLink href={`/users/${userId}`} id={userId} />;
  return (
    <>
      <PageHeader title={appealText.appeal}>
        <p>
          {a.overdue ? <Badge tone="overdue">{appealText.overdue}</Badge> : null} <Badge tone={a.status === 'open' ? 'neutral' : 'ok'}>{label('appealStatus', a.status)}</Badge>
        </p>
        <Facts
          items={[
            [common.id, <span className="mono" key="id">{a.id}</span>],
            [appealText.about, label('appealSubject', a.subjectKind)],
            [appealText.subject, page ? <IdLink key="subject" href={`/${page}/${a.subjectId}`} id={a.subjectId} /> : <span className="mono">{a.subjectId}</span>],
            ...(suspension ? [] : ([[appealText.member, account(a.userId)]] as [string, ReactNode][])),
            [appealText.decisionReason, label(suspension ? 'suspensionReason' : 'moderationReason', a.decisionReason)],
            [appealText.decisionAt, formatDateTime(a.decisionAt)],
            [appealText.decisionBy, account(detail.decisionBy)],
            [appealText.received, formatDateTime(a.createdAt)],
            [appealText.channel, label('appealChannel', a.channel)],
            ...(detail.recordedBy ? ([[appealText.recordedBy, account(detail.recordedBy)]] as [string, ReactNode][]) : []),
            ...(a.status === 'open'
              ? ([[appealText.due, formatDateTime(a.dueAt)]] as [string, ReactNode][])
              : ([
                  [appealText.decided, formatDateTime(a.closedAt)],
                  [appealText.decidedBy, detail.closedBy ? account(detail.closedBy) : common.unknown],
                  [common.note, detail.note ?? common.none],
                ] as [string, ReactNode][])),
          ]}
        />
      </PageHeader>

      <section className="panel" aria-labelledby="explanation-heading">
        <h2 id="explanation-heading">{appealText.explanation}</h2>
        {detail.explanation ? <blockquote className="quote">{detail.explanation}</blockquote> : <p>{appealText.explanationDeleted}</p>}
      </section>

      {a.status === 'open' ? (
        <section aria-labelledby="decision-heading" className="panel">
          <h2 id="decision-heading">{appealText.decision}</h2>
          {detail.blocked ? (
            <p>{appealText.blocked[detail.blocked] ?? appealText.blocked.permission}</p>
          ) : (
            <>
              {suspension ? <p className="hint">{appealText.answerByEmail}</p> : null}
              <form method="post" action={`/appeals/${a.id}/decide`} className="decision">
                <h3>{appealText.accept}</h3>
                <p className="hint">{suspension ? appealText.acceptSuspensionHint : appealText.acceptAdHint}</p>
                <CsrfField token={session.csrfToken} />
                <input type="hidden" name="decision" value="accept" />
                <NoteField id="accept-note" kept={accept} />
                <button type="submit">{appealText.accept}</button>
              </form>
              <form method="post" action={`/appeals/${a.id}/decide`} className="decision">
                <h3>{appealText.decline}</h3>
                <p className="hint">{suspension ? appealText.declineSuspensionHint : appealText.declineAdHint}</p>
                <CsrfField token={session.csrfToken} />
                <input type="hidden" name="decision" value="decline" />
                <NoteField id="decline-note" kept={decline} />
                <button type="submit" className="button-danger">
                  {appealText.decline}
                </button>
              </form>
            </>
          )}
        </section>
      ) : null}
    </>
  );
}
