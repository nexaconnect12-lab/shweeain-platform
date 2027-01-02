import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { notFound } from 'next/navigation';
import { CodeSelect, CsrfField, NoPermission, NoteField, PageHeader } from '@/components/ui';
import { UUID } from '@/lib/server/actions';
import { currentAdmin, takeKept } from '@/lib/server/session';
import { common, SUSPENSION_REASONS, userText } from '@/lib/strings';

export const metadata: Metadata = { title: userText.suspendTitle };

type Props = { params: Promise<{ id: string }> };

/** The confirmation step before a suspension: reason, note and an explicit confirmation. */
export default async function SuspendPage({ params }: Props) {
  const { id } = await params;
  if (!UUID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('users.suspend')) {
    return <NoPermission />;
  }

  const action = `/users/${id}/actions`;
  const kept = await takeKept(action, 'suspend');
  return (
    <>
      <PageHeader title={userText.suspendTitle}>
        <p className="mono">{id}</p>
      </PageHeader>
      <form method="post" action={action} className="decision panel">
        <p>{userText.suspendBody}</p>
        <CsrfField token={session.csrfToken} />
        <input type="hidden" name="action" value="suspend" />
        <input type="hidden" name="from" value="suspend" />
        <CodeSelect id="suspend-reason" name="reason" text={common.reason} codes={SUSPENSION_REASONS} group="suspensionReason" kept={kept} />
        <NoteField id="suspend-note" kept={kept} />
        <div className="field checkbox">
          <input id="confirm" name="confirm" type="checkbox" value="yes" required />
          <label htmlFor="confirm">{userText.confirm}</label>
        </div>
        <div className="actions">
          <button type="submit" className="button-danger">
            {userText.suspendButton}
          </button>
          <Link href={`/users/${id}`}>{common.back}</Link>
        </div>
      </form>
    </>
  );
}
