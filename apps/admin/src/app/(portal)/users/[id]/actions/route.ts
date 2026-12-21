import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { authText, errorText, SUSPENSION_REASONS, userText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Suspend (after the confirmation step) or lift a suspension. */
export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!UUID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  const userPage = `/users/${id}`;
  return handleAction(request, userPage, async (ctx) => {
    const kind = ctx.text('action');
    const note = ctx.text('note');
    if (note && note.length > 1000) {
      throw new ActionInputError(errorText.noteTooLong);
    }

    if (kind === 'suspend') {
      const reason = ctx.text('reason');
      if (!reason || !(SUSPENSION_REASONS as readonly string[]).includes(reason)) {
        throw new ActionInputError(errorText.reasonRequired);
      }

      if (ctx.text('confirm') !== 'yes') {
        throw new ActionInputError(userText.confirmRequired);
      }

      await ctx.post(path`/admin/v1/users/${id}/suspend`, { reason, note });
      return { flash: { kind: 'success', message: userText.suspended }, redirectTo: userPage };
    }

    if (kind === 'unsuspend') {
      await ctx.post(path`/admin/v1/users/${id}/unsuspend`, { note });
      return { flash: { kind: 'success', message: userText.unsuspended }, redirectTo: userPage };
    }

    throw new ActionInputError(errorText.unexpected);
  });
}
