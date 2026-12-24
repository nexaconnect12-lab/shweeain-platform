import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { authText, errorText, OUTCOMES, reportText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Resolve (with an outcome) or dismiss a report case. */
export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!UUID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  const page = `/reports/${id}`;
  return handleAction(request, page, async (ctx) => {
    const decision = ctx.text('decision');
    const note = ctx.text('note');
    if (note && note.length > 1000) {
      throw new ActionInputError(errorText.noteTooLong);
    }

    if (decision === 'resolve') {
      const outcome = ctx.text('outcome');
      if (!outcome || !(OUTCOMES as readonly string[]).includes(outcome)) {
        throw new ActionInputError(errorText.outcomeRequired);
      }

      await ctx.post(path`/admin/v1/reports/${id}/resolve`, { outcome, note });
      return { flash: { kind: 'success', message: reportText.resolved }, redirectTo: page };
    }

    if (decision === 'dismiss') {
      await ctx.post(path`/admin/v1/reports/${id}/dismiss`, { note });
      return { flash: { kind: 'success', message: reportText.dismissed }, redirectTo: page };
    }

    throw new ActionInputError(errorText.unexpected);
  });
}
