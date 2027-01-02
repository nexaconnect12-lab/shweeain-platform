import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { CsrfField, ErrorNotice, Facts, IdLink, NoPermission, PageHeader } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { Feedback } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, feedbackText, label } from '@/lib/strings';

export const metadata: Metadata = { title: feedbackText.one };

type Props = { params: Promise<{ id: string }> };

export default async function FeedbackDetailPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('reports.view')) {
    return <NoPermission />;
  }

  let f: Feedback;
  try {
    f = await adminGet<Feedback>(`/admin/v1/feedback/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={feedbackText.one} />
        <ErrorNotice error={error} />
      </>
    );
  }

  return (
    <>
      <PageHeader title={feedbackText.one}>
        <Facts
          items={[
            [feedbackText.status, label('feedbackStatus', f.status)],
            [feedbackText.topic, label('feedbackTopic', f.topic)],
            [feedbackText.received, formatDateTime(f.createdAt)],
            [feedbackText.language, f.language === 'my' ? feedbackText.myanmar : feedbackText.english],
            [feedbackText.email, f.email ? <a key="email" href={`mailto:${encodeURIComponent(f.email)}`}>{f.email}</a> : common.none],
            ...(f.status === 'done'
              ? ([
                  [feedbackText.doneAt, formatDateTime(f.doneAt)],
                  [feedbackText.doneBy, f.doneBy ? <IdLink key="by" href={`/users/${f.doneBy}`} id={f.doneBy} /> : common.unknown],
                ] as [string, ReactNode][])
              : []),
          ]}
        />
      </PageHeader>
      <section className="panel" aria-labelledby="message-heading">
        <h2 id="message-heading">{feedbackText.message}</h2>
        <blockquote className="quote">{f.text}</blockquote>
      </section>
      {f.hasScreenshot ? (
        <section className="panel" aria-labelledby="screenshot-heading">
          <h2 id="screenshot-heading">{feedbackText.screenshot}</h2>
          <div className="photos">
            <a href={`/feedback-screenshots/${f.id}`}>
              {/* eslint-disable-next-line @next/next/no-img-element */}
              <img src={`/feedback-screenshots/${f.id}`} alt={feedbackText.screenshotAlt} />
            </a>
          </div>
        </section>
      ) : null}
      {f.status === 'new' && me.permissions.includes('reports.handle') ? (
        <form method="post" action={`/feedback/${f.id}/done`} className="panel">
          <CsrfField token={session.csrfToken} />
          <button type="submit">{feedbackText.markDone}</button>
        </form>
      ) : null}
      {me.permissions.includes('reports.handle') ? (
        <form method="post" action={`/feedback/${f.id}/delete`} className="decision panel" aria-labelledby="delete-heading">
          <CsrfField token={session.csrfToken} />
          <h2 id="delete-heading">{feedbackText.deleteTitle}</h2>
          <p>{feedbackText.deleteHint}</p>
          <div className="field checkbox">
            <input id="confirm" name="confirm" type="checkbox" value="yes" required />
            <label htmlFor="confirm">{feedbackText.deleteConfirm}</label>
          </div>
          <div className="actions">
            <button type="submit" className="button-danger">{feedbackText.delete}</button>
          </div>
        </form>
      ) : null}
    </>
  );
}
