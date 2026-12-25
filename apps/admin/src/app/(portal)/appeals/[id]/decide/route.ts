import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import type { AppealDetail } from '@/lib/api/types';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { appealText, authText, common, errorText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Accept or decline an appeal. The API closes it instead when its subject is gone, so the answer decides the message. */
export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!UUID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  const page = `/appeals/${id}`;
  return handleAction(request, page, async (ctx) => {
    const decision = ctx.text('decision');
    const note = ctx.text('note');
    if (note && note.length > 1000) {
      throw new ActionInputError(errorText.noteTooLong);
    }

    if (decision !== 'accept' && decision !== 'decline') {
      throw new ActionInputError(errorText.unexpected);
    }

    const target = decision === 'accept' ? path`/admin/v1/appeals/${id}/accept` : path`/admin/v1/appeals/${id}/decline`;
    const result = await ctx.post<AppealDetail>(target, { note });
    return { flash: { kind: 'success', message: appealText.done[result?.appeal.status ?? 'closed'] ?? common.unknown }, redirectTo: page };
  });
}
