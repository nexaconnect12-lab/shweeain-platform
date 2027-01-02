import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { Badge, CodeSelect, CsrfField, ErrorNotice, Facts, IdLink, NoPermission, NoteField, PageHeader } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { CaseDetail, ReportCase } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { common, label, OUTCOMES, reportText } from '@/lib/strings';

export const metadata: Metadata = { title: reportText.caseTitle };

type Props = { params: Promise<{ id: string }> };

function subjectLink(c: ReportCase) {
  if (c.subjectKind === 'listing') {
    return <IdLink href={`/listings/${c.subjectId}`} id={c.subjectId} />;
  }

  if (c.subjectKind === 'wanted_request') {
    return <IdLink href={`/wanted/${c.subjectId}`} id={c.subjectId} />;
  }

  return (
    <span>
      <span className="mono">{c.subjectId}</span> <span className="hint">({reportText.noPage})</span>
    </span>
  );
}

export default async function CasePage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('reports.view')) {
    return <NoPermission />;
  }

  let detail: CaseDetail;
  try {
    detail = await adminGet<CaseDetail>(`/admin/v1/reports/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={reportText.caseTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const c = detail.case;
  const canHandle = me.permissions.includes('reports.handle') && c.status === 'open';
  const resolve = canHandle ? await takeKept(`/reports/${c.id}/decide`, 'resolve') : null;
  const dismiss = canHandle ? await takeKept(`/reports/${c.id}/decide`, 'dismiss') : null;
  return (
    <>
      <PageHeader title={reportText.caseTitle}>
        <p>
          {c.urgent ? <Badge tone="urgent">{reportText.urgent}</Badge> : null} {c.overdue ? <Badge tone="overdue">{reportText.overdue}</Badge> : null}{' '}
          <Badge tone={c.status === 'open' ? 'neutral' : 'ok'}>{label('caseStatus', c.status)}</Badge>
        </p>
        <Facts
          items={[
            [common.id, <span className="mono" key="id">{c.id}</span>],
            [reportText.kind, label('subjectKind', c.subjectKind)],
            [reportText.subject, subjectLink(c)],
            [reportText.reportedUser, <IdLink key="user" href={`/users/${c.reportedUserId}`} id={c.reportedUserId} />],
            [reportText.reportCount, String(c.reportCount)],
            [reportText.opened, formatDateTime(c.openedAt)],
            [reportText.lastReport, formatDateTime(c.lastReportAt)],
            [reportText.due, formatDateTime(c.dueAt)],
            ...(c.status !== 'open'
              ? ([
                  [reportText.closed, formatDateTime(c.closedAt)],
                  [reportText.closedBy, c.closedBy ? <IdLink key="closer" href={`/users/${c.closedBy}`} id={c.closedBy} /> : common.unknown],
                  [common.outcome, c.outcome ? label('outcome', c.outcome) : label('caseStatus', c.status)],
                  [common.note, c.note ?? common.none],
                ] as [string, ReactNode][])
              : []),
          ]}
        />
      </PageHeader>

      {canHandle ? (
        <section aria-labelledby="decision-heading" className="panel">
          <h2 id="decision-heading">{reportText.resolve}</h2>
          <form method="post" action={`/reports/${c.id}/decide`} className="decision">
            <p className="hint">{reportText.resolveHint}</p>
            <CsrfField token={session.csrfToken} />
            <input type="hidden" name="decision" value="resolve" />
            <CodeSelect id="outcome" name="outcome" text={common.outcome} codes={OUTCOMES} group="outcome" kept={resolve} />
            <NoteField id="resolve-note" kept={resolve} />
            <button type="submit">{reportText.resolve}</button>
          </form>
          <form method="post" action={`/reports/${c.id}/decide`} className="decision">
            <h3>{reportText.dismiss}</h3>
            <p className="hint">{reportText.dismissHint}</p>
            <CsrfField token={session.csrfToken} />
            <input type="hidden" name="decision" value="dismiss" />
            <NoteField id="dismiss-note" kept={dismiss} />
            <button type="submit" className="button-secondary">
              {reportText.dismiss}
            </button>
          </form>
        </section>
      ) : null}

      <section aria-labelledby="reports-heading" className="panel">
        <h2 id="reports-heading">{reportText.reports}</h2>
        <ol className="reports">
          {detail.reports.map((r) => (
            <li key={r.id}>
              <Facts
                items={[
                  [common.reason, label('reportReason', r.reason)],
                  [reportText.reporter, r.reporterId ? <IdLink key="reporter" href={`/users/${r.reporterId}`} id={r.reporterId} /> : common.unknown],
                  [common.created, formatDateTime(r.createdAt)],
                  [reportText.details, r.details ?? common.none],
                ]}
              />
              {r.evidence ? (
                <div className="evidence">
                  <h3>{reportText.evidence}</h3>
                  <Facts
                    items={[
                      [reportText.conversation, <span className="mono" key="conv">{r.evidence.conversationId}</span>],
                      [reportText.message, r.evidence.messageId ? <span className="mono">{r.evidence.messageId}</span> : common.none],
                      [
                        reportText.subjectTitle,
                        r.evidence.subjectKind && r.evidence.subjectId ? (
                          <span>
                            {label('subjectKind', r.evidence.subjectKind)}:{' '}
                            {r.evidence.subjectKind === 'listing' ? (
                              <Link href={`/listings/${r.evidence.subjectId}`}>{r.evidence.titleEn ?? r.evidence.subjectId}</Link>
                            ) : r.evidence.subjectKind === 'wanted_request' ? (
                              <Link href={`/wanted/${r.evidence.subjectId}`}>{r.evidence.titleEn ?? r.evidence.subjectId}</Link>
                            ) : (
                              (r.evidence.titleEn ?? r.evidence.subjectId)
                            )}
                            {r.evidence.titleMy ? (
                              <span className="secondary" lang="my">
                                {r.evidence.titleMy}
                              </span>
                            ) : null}
                          </span>
                        ) : (
                          common.none
                        ),
                      ],
                      [reportText.details, r.evidence.details ?? common.none],
                    ]}
                  />
                  {r.evidence.evidence ? (
                    <figure>
                      <figcaption>{reportText.evidenceText}</figcaption>
                      <blockquote className="quote">{r.evidence.evidence}</blockquote>
                    </figure>
                  ) : null}
                </div>
              ) : null}
            </li>
          ))}
        </ol>
      </section>
    </>
  );
}
