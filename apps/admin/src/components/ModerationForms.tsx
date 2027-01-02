import { CodeSelect, CsrfField, NoteField } from '@/components/ui';
import { takeKept } from '@/lib/server/session';
import { common, MODERATION_REASONS, moderationText } from '@/lib/strings';

/**
 * Approve, reject and remove for a listing or Room Wanted ad. Approve and reject apply to ads waiting for review;
 * remove takes down an ad that was published. The API decides finally (a wrong state answers 409).
 */
export async function ModerationForms({ kind, id, state, csrf }: { kind: 'listings' | 'wanted'; id: string; state: string; csrf: string }) {
  const action = `/${kind}/${id}/decide`;
  const pending = state === 'pending_review';
  // What the API accepts: a listing that is live or paused; a request that is not yet archived.
  const removable = kind === 'listings' ? state === 'active' || state === 'paused' : !pending && !['archived', 'removed', 'rejected', 'draft'].includes(state);
  if (!pending && !removable) {
    return null;
  }

  const rejected = pending ? await takeKept(action, 'reject') : null;
  const removed = removable ? await takeKept(action, 'remove') : null;
  return (
    <section aria-labelledby="decision-heading" className="panel">
      <h2 id="decision-heading">{moderationText.decisions}</h2>
      {pending ? (
        <>
          <form method="post" action={action} className="decision">
            <CsrfField token={csrf} />
            <input type="hidden" name="decision" value="approve" />
            <p className="hint">{moderationText.approveHint}</p>
            <button type="submit">{moderationText.approve}</button>
          </form>
          <form method="post" action={action} className="decision">
            <h3>{moderationText.reject}</h3>
            <p className="hint">{moderationText.rejectHint}</p>
            <CsrfField token={csrf} />
            <input type="hidden" name="decision" value="reject" />
            <CodeSelect id="reject-reason" name="reason" text={common.reason} codes={MODERATION_REASONS} group="moderationReason" kept={rejected} />
            <NoteField id="reject-note" kept={rejected} />
            <button type="submit" className="button-danger">
              {moderationText.reject}
            </button>
          </form>
        </>
      ) : null}
      {removable ? (
        <form method="post" action={action} className="decision">
          <h3>{moderationText.remove}</h3>
          <p className="hint">{moderationText.removeHint}</p>
          <CsrfField token={csrf} />
          <input type="hidden" name="decision" value="remove" />
          <CodeSelect id="remove-reason" name="reason" text={common.reason} codes={MODERATION_REASONS} group="moderationReason" kept={removed} />
          <NoteField id="remove-note" kept={removed} />
          <button type="submit" className="button-danger">
            {moderationText.remove}
          </button>
        </form>
      ) : null}
    </section>
  );
}
