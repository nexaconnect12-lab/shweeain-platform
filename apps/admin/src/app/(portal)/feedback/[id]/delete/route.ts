import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { ActionInputError, handleAction, refuse, UUID } from '@/lib/server/actions';
import { authText, feedbackText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!UUID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  return handleAction(request, `/feedback/${id}`, async (ctx) => {
    if (ctx.text('confirm') !== 'yes') {
      throw new ActionInputError(feedbackText.deleteUnconfirmed);
    }

    await ctx.post(path`/admin/v1/feedback/${id}/delete`, {});
    return { flash: { kind: 'success', message: feedbackText.deleted }, redirectTo: '/feedback' };
  });
}
