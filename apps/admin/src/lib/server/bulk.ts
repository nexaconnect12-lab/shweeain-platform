import type { NextRequest } from 'next/server';
import type { BulkRejectResult } from '@/lib/api/types';
import { chosenIds, rejectedMessage } from '@/lib/bulk';
import { handleAction } from '@/lib/server/actions';
import { bulkText, errorText, MODERATION_REASONS } from '@/lib/strings';

/** Rejects the ads confirmed on `/listings/reject` or `/wanted/reject`. The API enforces the limit and every rule. */
export async function rejectSeveral(request: NextRequest, kind: 'listings' | 'wanted'): Promise<Response> {
  return handleAction(request, `/${kind}`, async (ctx) => {
    const ids = chosenIds(ctx.form.getAll('id'));
    const reason = ctx.text('reason');
    const note = ctx.text('note');
    const problem =
      ids.length === 0
        ? bulkText.noneChosen
        : ctx.text('confirm') !== 'yes'
          ? bulkText.confirmRequired
          : !reason || !(MODERATION_REASONS as readonly string[]).includes(reason)
            ? errorText.reasonRequired
            : note && note.length > 1000
              ? errorText.noteTooLong
              : null;
    if (problem) {
      // Back to the confirmation page with the same ads.
      return { flash: { kind: 'error', message: problem }, redirectTo: `/${kind}/reject?${new URLSearchParams(ids.map((id) => ['id', id])).toString()}` };
    }

    const answer = await ctx.post<{ results: BulkRejectResult[] }>(`/admin/v1/${kind}/reject`, { ids, reason, note });
    return { flash: rejectedMessage(answer?.results ?? []), redirectTo: `/${kind}` };
  });
}
