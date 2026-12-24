import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { authText, errorText, MODERATION_REASONS, moderationText } from '@/lib/strings';

/** Approve, reject or remove a listing (`listings`) or Room Wanted ad (`wanted`) from the detail page's forms. */
export async function decide(request: NextRequest, kind: 'listings' | 'wanted', id: string): Promise<Response> {
  if (!UUID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  const page = `/${kind}/${id}`;
  return handleAction(request, page, async (ctx) => {
    const decision = ctx.text('decision');
    if (decision === 'approve') {
      await ctx.post(path`/admin/v1/${kind}/${id}/approve`);
      return { flash: { kind: 'success', message: moderationText.approved }, redirectTo: `/${kind}` };
    }

    if (decision !== 'reject' && decision !== 'remove') {
      throw new ActionInputError(errorText.unexpected);
    }

    const reason = ctx.text('reason');
    if (!reason || !(MODERATION_REASONS as readonly string[]).includes(reason)) {
      throw new ActionInputError(errorText.reasonRequired);
    }

    const note = ctx.text('note');
    if (note && note.length > 1000) {
      throw new ActionInputError(errorText.noteTooLong);
    }

    await ctx.post(path`/admin/v1/${kind}/${id}/${decision}`, { reason, note });
    return {
      flash: { kind: 'success', message: decision === 'reject' ? moderationText.rejected : moderationText.removed },
      redirectTo: decision === 'reject' ? `/${kind}` : page,
    };
  });
}
