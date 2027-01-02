import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import type { AppealDetail } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { appealText, authText, errorText, SUSPENSION_REASONS, userText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Suspend (after the confirmation step), lift a suspension, or record an appeal the member sent by email. */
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
      ctx.formPage = ctx.text('from') === 'suspend' ? `${userPage}/suspend` : null; // not for "apply again" on the account's page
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

    if (kind === 'data-link') {
      const sent = await ctx.post<{ expiresAt: string }>(path`/admin/v1/users/${id}/data-link`);
      return { flash: { kind: 'success', message: `${userText.dataLinkSent} ${formatDateTime(sent?.expiresAt)}.` }, redirectTo: userPage };
    }

    if (kind === 'appeal') {
      const explanation = ctx.text('explanation');
      // Browsers send line breaks as two characters.
      if (!explanation || explanation.replace(/\r\n/g, '\n').length > 1000) {
        throw new ActionInputError(appealText.explanationRequired);
      }

      const receivedOn = ctx.text('receivedOn');
      if (!receivedOn || !/^\d{4}-\d{2}-\d{2}$/.test(receivedOn)) {
        throw new ActionInputError(appealText.dateRequired);
      }

      const recorded = await ctx.post<AppealDetail>(path`/admin/v1/users/${id}/appeals`, { explanation: explanation.replace(/\r\n/g, '\n'), receivedOn });
      return { flash: { kind: 'success', message: appealText.recorded }, redirectTo: recorded ? `/appeals/${recorded.appeal.id}` : userPage };
    }

    throw new ActionInputError(errorText.unexpected);
  });
}
